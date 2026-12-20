using System.Diagnostics;
using System.Text;
using System.Text.Json;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TourV.Application.Abstractions;
using TourV.Application.Common;
using TourV.Domain.Ai;
using TourV.Domain.Places;
using TourV.Domain.Social;

namespace TourV.Application.Ai;

/// <summary>AI03: the places tagged in the post (1-10) and the user's own notes or draft (optional).</summary>
public sealed record PostSuggestionRequest(IReadOnlyList<Guid> PlaceIds, string? Draft, string? ApprovedContent = null);

/// <summary>A suggestion the user edits before posting. Hashtags start with '#'.</summary>
public sealed record PostSuggestionDto(string Title, string Content, IReadOnlyList<string> Hashtags, string Model, int Attempts, int LatencyMs);

public sealed record ParsedPostSuggestion(bool Success, string? Error, string Title, string Content, IReadOnlyList<string> Hashtags);

/// <summary>Reads and cleans the JSON answer of AI03 (pure, unit tested).</summary>
public static class PostSuggestionParser
{
    public const int MaxTitleLength = 100;
    public const int MaxContentLength = 1500;
    public const int MaxHashtags = 6;

    public static ParsedPostSuggestion Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return Fail("Phản hồi rỗng.");
        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        if (start < 0 || end <= start) return Fail("Không tìm thấy đối tượng JSON.");
        try
        {
            using var doc = JsonDocument.Parse(text[start..(end + 1)], new JsonDocumentOptions { AllowTrailingCommas = true });
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return Fail("Phản hồi không phải đối tượng JSON.");
            var title = Clean(Str(root, "title"), MaxTitleLength);
            // Small models sometimes put the hashtags at the end of "content": move them to the list.
            var (body, trailingTags) = SplitTrailingHashtags(Str(root, "content"));
            var content = Clean(body, MaxContentLength);
            if (title.Length == 0) return Fail("Thiếu \"title\".");
            if (content.Length == 0) return Fail("Thiếu \"content\".");
            var listed = root.TryGetProperty("hashtags", out var h) && h.ValueKind == JsonValueKind.Array
                ? h.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString())
                : [];
            var tags = listed.Concat(trailingTags).Select(CleanHashtag).OfType<string>()
                .Where(t => !PromptExampleTags.Contains(t)).DistinctBy(HashtagParser.Normalize).Take(MaxHashtags).ToList();
            return new ParsedPostSuggestion(true, null, title, content, tags);
        }
        catch (JsonException ex)
        {
            return Fail($"JSON không hợp lệ ({ex.Message.Split('.')[0]}).");
        }
    }

    /// <summary>The placeholder used as the format example in post-system.txt: dropped if the model copies it.</summary>
    private static readonly HashSet<string> PromptExampleTags = new(StringComparer.OrdinalIgnoreCase) { "#TenDiaDiem", "#TenTinh" };

    /// <summary>
    /// "Mình đã ghé Dinh Độc Lập. #DinhDocLap #Di TichLichSu" -> ("Mình đã ghé Dinh Độc Lập.", ["DinhDocLap", "Di TichLichSu"]).
    /// Only a block of hashtags at the end is taken (no sentence end after its first "#"); a "#" inside a sentence stays.
    /// </summary>
    public static (string Body, IReadOnlyList<string> Tags) SplitTrailingHashtags(string content)
    {
        var text = content.TrimEnd();
        for (var i = 0; i < text.Length - 1; i++)
        {
            if (text[i] != '#' || !char.IsLetterOrDigit(text[i + 1]) || (i > 0 && !char.IsWhiteSpace(text[i - 1]))) continue;
            var tail = text[i..];
            if (tail.IndexOfAny(['.', '!', '?', ',']) >= 0) continue;
            var tags = tail.Split('#', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            return (text[..i].TrimEnd(), tags);
        }
        return (text, []);
    }

    /// <summary>"#Đà Lạt" -> "#ĐàLạt", "cafe-sài gòn" -> "#cafesàigòn"; null when nothing usable is left (or no letter).</summary>
    public static string? CleanHashtag(string? raw)
    {
        if (raw is null) return null;
        var sb = new StringBuilder();
        foreach (var c in raw.Normalize(NormalizationForm.FormC))
            if (char.IsLetterOrDigit(c) || c == '_') sb.Append(c);
        var tag = sb.ToString();
        if (tag.Length == 0 || !tag.Any(char.IsLetter)) return null;
        return "#" + (tag.Length > HashtagParser.MaxLength ? tag[..HashtagParser.MaxLength] : tag);
    }

    private static string Str(JsonElement root, string name) =>
        root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    /// <summary>Trims, removes a markdown heading/bold marker and cuts at the limit (on a word boundary when possible).</summary>
    private static string Clean(string s, int max)
    {
        s = s.Trim().Trim('*', '#', '"').Trim();
        if (s.Length <= max) return s;
        var cut = s.LastIndexOf(' ', max);
        return (cut > max / 2 ? s[..cut] : s[..max]).TrimEnd() + "…";
    }

    private static ParsedPostSuggestion Fail(string error) => new(false, error, "", "", []);
}

public interface IPostWritingService
{
    Task<string> PreviewAsync(PostSuggestionRequest request, CancellationToken ct);
    Task<PostSuggestionDto> SuggestAsync(Guid userId, PostSuggestionRequest request, CancellationToken ct);
}

/// <summary>
/// AI03: suggests a title, a short description and hashtags for a post from its tagged places and the user's notes.
/// Only place data and the user's own notes are sent to Llama (no name, e-mail or phone). The answer is a suggestion:
/// the app puts it in the editor and the user changes it before posting.
/// </summary>
public sealed class PostWritingService(
    IAppDbContext db,
    ILlmClient llm,
    IPromptStore prompts,
    TimeProvider clock,
    ILogger<PostWritingService> logger) : IPostWritingService
{
    public const int MaxRetries = 2;
    public const int MaxDraftLength = 2000;

    public async Task<string> PreviewAsync(PostSuggestionRequest request, CancellationToken ct)
    {

        var ids = request.PlaceIds.Distinct().ToList();
        var places = await db.Places.AsNoTracking()
            .Where(p => ids.Contains(p.Id) && p.Status == PlaceStatus.Approved)
            .Select(p => new PostPromptPlace(p.Id, p.Name, p.Category.Name, p.Province != null ? p.Province.Name : null,
                p.Tags.Select(t => t.Tag.Name).ToList(), p.Description))
            .ToListAsync(ct);
        if (places.Count == 0) throw AppException.BadRequest("ai_no_places", Messages.PostNeedsPlace);

        var draft = TripNote.RedactPii(request.Draft);
        var values = new Dictionary<string, string>
        {
            // in the order the user tagged them
            ["places"] = PostPrompt.PlaceList(places.OrderBy(p => ids.IndexOf(p.Id))),
            ["draft"] = string.IsNullOrEmpty(draft) ? "(không có)" : draft,
        };
        return TripNote.RedactPii(PromptTemplate.Fill(prompts.Get("post-user"), values))!;
    }

    public async Task<PostSuggestionDto> SuggestAsync(Guid userId, PostSuggestionRequest request, CancellationToken ct)
    {
        var content = await PreviewAsync(request, ct);
        if (!string.Equals(content, request.ApprovedContent, StringComparison.Ordinal))
            throw AppException.BadRequest("ai_consent_required", "Hãy xem lại nội dung và đồng ý gửi cho Google Gemini.");
        using var rateLease = await AiRateLimit.AcquireAsync(db, userId, AiKinds.Post, clock, ct);
        var system = prompts.Get("post-system");
        var messages = new List<LlmMessage> { LlmMessage.User(content) };

        var watch = Stopwatch.StartNew();
        var log = new AiRequestLog { UserId = userId, Kind = AiKinds.Post };
        ParsedPostSuggestion? parsed = null;
        try
        {
            for (var attempt = 1; attempt <= MaxRetries + 1; attempt++)
            {
                log.Attempts = attempt;
                var reply = await llm.CompleteAsync(system, messages, ct);
                log.Model = reply.Model;
                parsed = PostSuggestionParser.Parse(reply.Text);
                if (attempt == 1) log.JsonValidFirstTry = parsed.Success;
                if (parsed.Success) break;
                messages.Add(LlmMessage.Assistant(reply.Text.Length > 4000 ? reply.Text[..4000] : reply.Text));
                messages.Add(LlmMessage.User(PromptTemplate.Fill(prompts.Get("post-retry"), new Dictionary<string, string> { ["error"] = parsed.Error! })));
            }
        }
        catch (OperationCanceledException)
        {
            log.Error = "cancelled";
            await SaveLogAsync(log, watch);
            throw;
        }
        catch (Exception ex) when (ex is not AppException)
        {
            logger.LogWarning("AI03 provider unavailable");
            log.Error = "provider_unavailable";
            await SaveLogAsync(log, watch);
            throw new AppException(503, "ai_unavailable", Messages.AiUnavailable);
        }

        if (parsed is not { Success: true })
        {
            log.Error = "invalid_response";
            await SaveLogAsync(log, watch);
            throw new AppException(502, "ai_no_valid_post", Messages.AiNoValidPost);
        }
        log.Success = true;
        log.ItemsReturned = parsed.Hashtags.Count;
        await SaveLogAsync(log, watch);
        logger.LogInformation("AI03 post: model {Model}, {Attempts} attempts, {Ms} ms", log.Model, log.Attempts, log.LatencyMs);
        return new PostSuggestionDto(parsed.Title, parsed.Content, parsed.Hashtags, log.Model, log.Attempts, log.LatencyMs);
    }


    private async Task SaveLogAsync(AiRequestLog log, Stopwatch watch)
    {
        log.LatencyMs = (int)watch.ElapsedMilliseconds;
        db.AiRequestLogs.Add(log);
        await db.SaveChangesAsync(CancellationToken.None);
    }

    private static string? Truncate(string? s) => s is null ? null : s.Length <= 500 ? s : s[..500];
}

internal sealed class PostSuggestionRequestValidator : AbstractValidator<PostSuggestionRequest>
{
    public PostSuggestionRequestValidator()
    {
        RuleFor(x => x.PlaceIds).NotNull().Must(p => p.Count is >= Post.MinPlaces and <= 10).WithMessage(Messages.PostNeedsPlace);
        RuleFor(x => x.Draft).MaximumLength(PostWritingService.MaxDraftLength).WithMessage(Messages.AiDraftTooLong(PostWritingService.MaxDraftLength));
    }
}

/// <summary>A tagged place as sent to the LLM for AI03.</summary>
public sealed record PostPromptPlace(Guid Id, string Name, string Category, string? Province, IReadOnlyList<string> Tags, string? Description);

/// <summary>
/// AI03 place list for the prompt. Each place has its description (from Wikipedia/admin, shortened) on a "Thông tin:" line,
/// so the model writes from facts instead of inventing history; places without one get "Thông tin: Chưa có dữ liệu" and
/// the prompt tells the model not to state specific facts about them.
/// </summary>
public static class PostPrompt
{
    public const int MaxDescriptionLength = 500;

    /// <summary>"- Chợ Bến Thành (Tham quan, TP. Hồ Chí Minh) – Chợ, Ẩm thực đường phố" + "\n  Thông tin: …".</summary>
    public static string PlaceList(IEnumerable<PostPromptPlace> places) => string.Join('\n', places.Select(p =>
    {
        var line = $"- {p.Name} ({p.Category}{(p.Province is null ? "" : ", " + p.Province)})" +
                   (p.Tags.Count > 0 ? $" – {string.Join(", ", p.Tags)}" : "");
        var info = ShortDescription(p.Description);
        return $"{line}\n  Thông tin: {info ?? PromptTemplate.NoData}";
    }));

    /// <summary>Whitespace collapsed; cut at the last sentence end within the limit (or at a word, with "…").</summary>
    public static string? ShortDescription(string? description)
    {
        if (string.IsNullOrWhiteSpace(description)) return null;
        var text = string.Join(' ', description.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (text.Length <= MaxDescriptionLength) return text;
        var cut = text[..MaxDescriptionLength];
        var sentence = cut.LastIndexOf(". ", StringComparison.Ordinal);
        if (sentence >= MaxDescriptionLength / 3) return cut[..(sentence + 1)];
        var space = cut.LastIndexOf(' ');
        return (space > 0 ? cut[..space] : cut).TrimEnd(',', ';', ':') + "…";
    }
}
