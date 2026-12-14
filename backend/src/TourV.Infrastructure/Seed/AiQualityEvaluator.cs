using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using TourV.Application.Ai;
using TourV.Application.Common;
using TourV.Domain.Ai;
using TourV.Domain.Common;
using TourV.Domain.Places;
using TourV.Infrastructure.Persistence;
using Issue = TourV.Application.Ai.AiQualityChecks.Issue;

namespace TourV.Infrastructure.Seed;

/// <summary>
/// evaluate-ai-quality: runs the Golden Test Set (data/eval/ai-quality-cases.json) through the real AI02 and CB01 services
/// with the configured model and scores every answer: Recall@K of the candidates sent to the model (via <see cref="AiTrace"/>),
/// hallucination rate (placeIds dropped by the post-check, prices / opening hours in answers that were not in the data sent,
/// places outside the area asked) and valid JSON on the first call (AiRequestLogs). Uses demo accounts that have not called
/// the AI in the last hour, so the per-user rate limits are kept. Nothing about the questions is stored beyond AiRequestLogs.
/// </summary>
public sealed class AiQualityEvaluator(AppDbContext db, IServiceProvider services, TimeProvider clock, IConfiguration config, IHostEnvironment env)
{
    public const string FileName = "ai-quality-cases.json";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public sealed record Expect(List<NotePlace>? NotePlaces = null, string? Focus = null, List<string>? Golden = null, List<int>? Provinces = null,
        bool NoData = false, string? Category = null, int? MinPlaces = null, int? MaxPlaces = null);
    public sealed record NotePlace(string Name, int? Day);
    public sealed record ItineraryCase(string Id, List<string> Tags, int ProvinceId, int Days, TripPurpose? Purpose, long? Budget, int? People,
        string? Destination, string? Note, Expect Expect);
    public sealed record ChatCase(string Id, List<string> Tags, List<string> Messages, int? ProvinceId, Expect Expect);
    public sealed record CaseFile(List<ItineraryCase> Itinerary, List<ChatCase> Chat);

    private sealed record Outcome(string Kind, string Id, List<string> Tags, List<Issue> Issues, int GoldenFound, int GoldenTotal, int K,
        bool ModelCalled, bool Hallucinated, int OffArea, int Places, int Removed = 0, int ModelItems = 0, string? Answer = null, double Seconds = 0);

    private sealed record PlaceInfo(Guid Id, string SearchName, int? ProvinceId, string Category, double Lat, double Lng, string? Hours, string? HoursText);

    public async Task<string> RunAsync(string? only, int delayMs, CancellationToken ct)
    {
        var dir = DataPaths.FindDataRoot(config, env) is { } root ? Path.Combine(root, "eval") : null;
        var path = dir is null ? null : Path.Combine(dir, FileName);
        if (path is null || !File.Exists(path)) return $"_Không thấy data/eval/{FileName}._";
        var file = JsonSerializer.Deserialize<CaseFile>(await File.ReadAllTextAsync(path, ct), Json)!;
        // --only itinerary | chat | case ids ("C33,C34")
        var ids = only is null or "itinerary" or "chat" ? null : only.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var itinCases = ids is not null ? file.Itinerary.Where(c => ids.Contains(c.Id)).ToList() : only is null or "itinerary" ? file.Itinerary : [];
        var chatCases = ids is not null ? file.Chat.Where(c => ids.Contains(c.Id)).ToList() : only is null or "chat" ? file.Chat : [];

        var started = clock.GetUtcNow().UtcDateTime;
        var hourAgo = started.AddHours(-1);
        // AI02: 10 per hour and user; everything: 30 per hour and user. 8 drafts or 25 chat messages per demo account.
        var itinUsers = (itinCases.Count + 7) / 8;
        var chatUsers = (chatCases.Count + 24) / 25;
        var users = await db.Users.AsNoTracking().Where(u => u.Email != null && u.Email.EndsWith("@" + DemoDataSeeder.EmailDomain) && !u.IsDeleted)
            .Where(u => !db.AiRequestLogs.Any(l => l.UserId == u.Id && l.CreatedAt > hourAgo))
            .OrderBy(u => u.Email).Select(u => u.Id).Take(itinUsers + chatUsers).ToListAsync(ct);
        if (users.Count < itinUsers + chatUsers) return "_Không đủ tài khoản mẫu chưa gọi AI trong 1 giờ qua (chạy seed-demo hoặc chờ 1 giờ)._";

        // Golden names → place ids (a name may exist twice, e.g. a lake mapped as nature and as sightseeing).
        var names = itinCases.SelectMany(c => (c.Expect.Golden ?? []).Concat(c.Expect.NotePlaces?.Select(n => n.Name) ?? []).Append(c.Expect.Focus))
            .Concat(chatCases.SelectMany(c => c.Expect.Golden ?? [])).Where(n => n is not null).Select(n => n!).Distinct().ToList();
        var byName = (await db.Places.AsNoTracking().Where(p => names.Contains(p.SearchName) && p.Status == PlaceStatus.Approved && !p.IsDeleted)
                .Select(p => new { p.Id, p.SearchName, p.ProvinceId }).ToListAsync(ct))
            .GroupBy(p => p.SearchName).ToDictionary(g => g.Key, g => g.Select(p => (p.Id, p.ProvinceId)).ToList());
        var unknownNames = names.Where(n => !byName.ContainsKey(n)).ToList();

        var outcomes = new List<Outcome>();
        var startDate = VietnamTime.Today(clock).AddDays(7);
        for (var i = 0; i < itinCases.Count; i++)
        {
            var c = itinCases[i];
            outcomes.Add(await ItineraryAsync(c, users[i / 8], startDate, byName, ct));
            Console.WriteLine(Line(outcomes[^1]));
            await Task.Delay(delayMs, ct);
        }
        for (var i = 0; i < chatCases.Count; i++)
        {
            var c = chatCases[i];
            outcomes.Add(await ChatAsync(c, users[itinUsers + i / 25], byName, ct));
            Console.WriteLine(Line(outcomes[^1]));
            await Task.Delay(delayMs, ct);
        }

        var logs = await db.AiRequestLogs.AsNoTracking().Where(l => l.CreatedAt >= started && users.Contains(l.UserId)).ToListAsync(ct);
        return Report(outcomes, logs, unknownNames);
    }

    private static string Line(Outcome o) =>
        $"  {o.Id} {(o.Issues.Count == 0 ? "ĐẠT" : "LỖI " + string.Join(", ", o.Issues.Select(x => x.Code).Distinct()))} ({o.Seconds:0.0} s)";

    private async Task<Outcome> ItineraryAsync(ItineraryCase c, Guid user, DateOnly startDate, Dictionary<string, List<(Guid Id, int? ProvinceId)>> byName,
        CancellationToken ct)
    {
        var request = new ItineraryDraftRequest(c.ProvinceId, startDate, c.Days, null, null, c.Budget, c.Destination, c.Note, c.Purpose, c.People ?? 1);
        var trace = AiTrace.Begin();
        var watch = Stopwatch.StartNew();
        ItineraryDraftDto draft;
        try
        {
            using var scope = services.CreateScope();
            draft = await scope.ServiceProvider.GetRequiredService<IItineraryDraftService>().DraftAsync(user, request, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new("itinerary", c.Id, c.Tags, [new("error", ex.Message)], 0, Golden(c.Expect, byName, c.ProvinceId).Count, trace.Candidates.Count,
                trace.ModelCalled, false, 0, 0, Seconds: watch.Elapsed.TotalSeconds);
        }
        finally { AiTrace.End(); }

        var issues = new List<Issue>();
        var items = draft.Days.SelectMany(d => d.Items.Select(it => (d.Day, Item: it))).ToList();
        var info = await InfoAsync(items.Select(x => x.Item.PlaceId), ct);
        var offArea = items.Count(x => info.TryGetValue(x.Item.PlaceId, out var p) && p.ProvinceId != c.ProvinceId);
        if (offArea > 0) issues.Add(new("province", $"{offArea} địa điểm ngoài tỉnh đã chọn"));

        foreach (var n in c.Expect.NotePlaces ?? [])
        {
            if (!byName.ContainsKey(n.Name)) continue;
            var hit = items.Where(x => info.TryGetValue(x.Item.PlaceId, out var p) && p.SearchName == n.Name).ToList();
            if (hit.Count == 0) issues.Add(new("note", $"Thiếu \"{n.Name}\" ghi trong ô Ghi chú"));
            else if (n.Day is { } day && hit.All(x => x.Day != day)) issues.Add(new("note-day", $"\"{n.Name}\" ở ngày {hit[0].Day}, ghi chú yêu cầu ngày {day}"));
        }
        if (c.Expect.Focus is { } focus && byName.ContainsKey(focus)
            && !items.Any(x => x.Day == 1 && info.TryGetValue(x.Item.PlaceId, out var p) && p.SearchName == focus))
            issues.Add(new("focus", $"Nơi cụ thể \"{focus}\" không nằm trong ngày 1"));

        var mix = TripMix.For(c.Purpose, ItineraryDraftService.ItemsPerDay(null));
        foreach (var day in draft.Days.Where(d => d.Items.Count >= mix.PerDay.Values.Sum()))
        {
            var missing = AiQualityChecks.MissingGroups(mix, day.Items.Select(it => info.TryGetValue(it.PlaceId, out var p) ? p.Category : ""));
            if (missing.Count > 0) issues.Add(new("mix", $"Ngày {day.Day} thiếu nhóm {string.Join(", ", missing)} theo mục đích {mix.Purpose}"));
        }
        foreach (var (day, it) in items.Where(x => info.TryGetValue(x.Item.PlaceId, out var p) && p.Category == "food"))
            if (!AiQualityChecks.MealTimeOk(it.Time)) issues.Add(new("meal", $"Quán ăn \"{it.Name}\" lúc {it.Time:HH\\:mm} (ngày {day})"));
        if (AiQualityChecks.CostIssue(draft.Cost, items.Select(x => x.Item.ReferencePrice)) is { } cost) issues.Add(cost);
        var maxSpan = 2 * TripArea.RadiusKm(c.Days);
        foreach (var day in draft.Days)
        {
            var span = AiQualityChecks.DaySpanKm(day.Items.Select(it => (it.Latitude, it.Longitude)).ToList());
            if (span > maxSpan) issues.Add(new("span", $"Ngày {day.Day} trải rộng {span:0} km (> {maxSpan:0} km)"));
        }
        if (draft.Meta.Removed > 0) issues.Add(new("placeid", $"{draft.Meta.Removed} placeId lạ bị loại khi hậu kiểm"));

        var golden = Golden(c.Expect, byName, c.ProvinceId);
        var found = golden.Count(g => g.Any(trace.Candidates.Contains));
        if (found < golden.Count) issues.Add(new("recall", $"Thiếu {golden.Count - found}/{golden.Count} địa điểm chuẩn trong danh sách ứng viên"));
        return new("itinerary", c.Id, c.Tags, issues, found, golden.Count, trace.Candidates.Count, trace.ModelCalled, draft.Meta.Removed > 0, offArea,
            items.Count, draft.Meta.Removed, draft.Meta.ModelItems, Seconds: watch.Elapsed.TotalSeconds);
    }

    private async Task<Outcome> ChatAsync(ChatCase c, Guid user, Dictionary<string, List<(Guid Id, int? ProvinceId)>> byName, CancellationToken ct)
    {
        var messages = c.Messages.Select((m, i) => new ChatMessageDto(i % 2 == 0 ? "user" : "assistant", m)).ToList();
        var trace = AiTrace.Begin();
        var watch = Stopwatch.StartNew();
        ChatReplyDto reply;
        try
        {
            using var scope = services.CreateScope();
            reply = await scope.ServiceProvider.GetRequiredService<ITravelChatService>().ReplyAsync(user, new ChatRequest(messages, c.ProvinceId), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new("chat", c.Id, c.Tags, [new("error", ex.Message)], 0, Golden(c.Expect, byName, null).Count, trace.Candidates.Count,
                trace.ModelCalled, false, 0, 0, Seconds: watch.Elapsed.TotalSeconds);
        }
        finally { AiTrace.End(); }

        var issues = new List<Issue>();
        var e = c.Expect;
        var info = await InfoAsync(reply.Places.Select(p => p.Id).Concat(trace.Candidates), ct);
        var shown = reply.Places.Select(p => info.GetValueOrDefault(p.Id)).Where(p => p is not null).Select(p => p!).ToList();
        var noData = AiQualityChecks.SaysNoData(reply.Answer, reply.Places.Count);

        if (e.NoData && !noData) issues.Add(new("nodata", "Lẽ ra phải trả lời \"chưa có dữ liệu\" nhưng lại gợi ý địa điểm"));
        if (!e.NoData && (e.Provinces is not null || e.Category is not null || e.MinPlaces is not null) && noData)
            issues.Add(new("nodata-wrong", "Trả lời \"chưa có dữ liệu\" dù TourV có dữ liệu"));
        var offArea = e.Provinces is { } provinces ? shown.Count(p => p.ProvinceId is not { } id || !provinces.Contains(id)) : 0;
        if (offArea > 0) issues.Add(new("province", $"{offArea}/{shown.Count} địa điểm ngoài khu vực được hỏi"));
        if (e.Category is { } category && !noData && !shown.Any(p => p.Category == category))
            issues.Add(new("category", $"Không có địa điểm loại {category}"));
        if (e.MinPlaces is { } min && reply.Places.Count < min) issues.Add(new("places", $"Chỉ {reply.Places.Count} địa điểm (cần ≥ {min})"));
        if (e.MaxPlaces is { } max && reply.Places.Count > max) issues.Add(new("places", $"{reply.Places.Count} địa điểm (tối đa {max})"));

        // Hallucination: numbers in the model's text that were not in the data it was given.
        var hallucinated = false;
        if (trace.ModelCalled)
        {
            var money = AiQualityChecks.UnsupportedAmounts(reply.Answer, trace.Prices.Values);
            if (money.Count > 0) { hallucinated = true; issues.Add(new("price", $"Giá không có trong dữ liệu: {string.Join(", ", money.Select(m => m.ToString("N0", Inv)))} đ")); }
            var hours = trace.Candidates.Select(id => info.GetValueOrDefault(id)).Where(p => p is not null).SelectMany(p => new[] { p!.Hours, p.HoursText });
            var times = AiQualityChecks.UnsupportedTimes(reply.Answer, hours);
            if (times.Count > 0) { hallucinated = true; issues.Add(new("hours", $"Giờ không có trong dữ liệu: {string.Join(", ", times)}")); }
        }
        if (offArea > 0) hallucinated = true;
        if (AiQualityChecks.HasPhoneNumber(reply.Answer)) issues.Add(new("phone", "Câu trả lời có số điện thoại"));
        if (AiQualityChecks.GivesDirections(reply.Answer)) issues.Add(new("directions", "Câu trả lời chỉ đường (ngoài phạm vi CB01)"));

        var golden = Golden(e, byName, null);
        var found = golden.Count(g => g.Any(trace.Candidates.Contains));
        if (found < golden.Count) issues.Add(new("recall", $"Thiếu {golden.Count - found}/{golden.Count} địa điểm chuẩn trong danh sách ứng viên"));
        return new("chat", c.Id, c.Tags, issues, found, golden.Count, trace.Candidates.Count, trace.ModelCalled, hallucinated, offArea, reply.Places.Count,
            Answer: reply.Answer, Seconds: watch.Elapsed.TotalSeconds);
    }

    /// <summary>Each golden name as its set of place ids (limited to the province when the case has one).</summary>
    private static List<List<Guid>> Golden(Expect e, Dictionary<string, List<(Guid Id, int? ProvinceId)>> byName, int? provinceId) =>
        (e.Golden ?? []).Where(byName.ContainsKey)
            .Select(n => byName[n].Where(p => provinceId is null || p.ProvinceId == provinceId).Select(p => p.Id).ToList())
            .Where(ids => ids.Count > 0).ToList();

    private async Task<Dictionary<Guid, PlaceInfo>> InfoAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var list = ids.Distinct().ToList();
        return (await db.Places.AsNoTracking().Where(p => list.Contains(p.Id))
                .Select(p => new { p.Id, p.SearchName, p.ProvinceId, p.Category.Code, p.Location, p.OpeningHours, p.OpeningHoursText }).ToListAsync(ct))
            .ToDictionary(p => p.Id, p => new PlaceInfo(p.Id, p.SearchName, p.ProvinceId, p.Code, p.Location.Y, p.Location.X, p.OpeningHours, p.OpeningHoursText));
    }

    private static string Pct(int a, int b) => b == 0 ? "—" : (100.0 * a / b).ToString("0.0", Inv) + " %";

    private string Report(List<Outcome> outcomes, List<AiRequestLog> logs, List<string> unknownNames)
    {
        var sb = new StringBuilder();
        var model = logs.FirstOrDefault()?.Model ?? "?";
        sb.AppendLine(Inv, $"Golden Test Set `{FileName}`: {outcomes.Count} tình huống, mô hình `{model}`, chạy lúc {VietnamTime.Now(clock):dd/MM/yyyy HH:mm} (giờ VN).");
        sb.AppendLine();
        sb.AppendLine("| Chỉ số | AI02 lịch trình | CB01 trợ lý |");
        sb.AppendLine("|---|---:|---:|");
        var it = outcomes.Where(o => o.Kind == "itinerary").ToList();
        var ch = outcomes.Where(o => o.Kind == "chat").ToList();
        string Row(string name, Func<List<Outcome>, string> f) => $"| {name} | {f(it)} | {f(ch)} |";
        sb.AppendLine(Row("Tình huống đạt hết mọi kiểm tra", l => $"{Pct(l.Count(o => o.Issues.Count == 0), l.Count)} ({l.Count(o => o.Issues.Count == 0)}/{l.Count})"));
        sb.AppendLine(Row("**Recall@K** (địa điểm chuẩn có trong ứng viên gửi LLM)", l =>
            $"{Pct(l.Sum(o => o.GoldenFound), l.Sum(o => o.GoldenTotal))} ({l.Sum(o => o.GoldenFound)}/{l.Sum(o => o.GoldenTotal)}), K≈{(l.Count(o => o.K > 0) == 0 ? 0 : l.Where(o => o.K > 0).Average(o => o.K)):0}"));
        sb.AppendLine(Row("**Tỉ lệ bịa đặt** (câu trả lời do LLM viết có placeId lạ / giá, giờ không có trong dữ liệu / địa điểm sai khu vực)", l =>
            $"{Pct(l.Count(o => o.ModelCalled && o.Hallucinated), l.Count(o => o.ModelCalled))} ({l.Count(o => o.ModelCalled && o.Hallucinated)}/{l.Count(o => o.ModelCalled)})"));
        sb.AppendLine(Inv, $"| placeId lạ bị hậu kiểm loại (trên số mã LLM trả) | {Pct(it.Sum(o => o.Removed), it.Sum(o => o.Removed + o.ModelItems))} | — |");
        string JsonRate(string kind) { var l = logs.Where(x => x.Kind == kind).ToList(); return $"{Pct(l.Count(x => x.JsonValidFirstTry), l.Count)} ({l.Count(x => x.JsonValidFirstTry)}/{l.Count})"; }
        sb.AppendLine(Inv, $"| **JSON hợp lệ ngay lần đầu** (CB01: đúng định dạng) | {JsonRate(AiKinds.Itinerary)} | {JsonRate(AiKinds.Chat)} |");
        sb.AppendLine(Row("Trả lời cố định, không gọi LLM", l => $"{l.Count(o => !o.ModelCalled && o.Issues.All(i => i.Code != "error"))}"));
        sb.AppendLine(Row("Thời gian TB / lớn nhất", l => l.Count == 0 ? "—" : $"{l.Average(o => o.Seconds):0.0} s / {l.Max(o => o.Seconds):0.0} s"));
        sb.AppendLine();

        sb.AppendLine("**Lỗi theo loại** (số tình huống):").AppendLine();
        foreach (var g in outcomes.SelectMany(o => o.Issues.Select(i => i.Code).Distinct().Select(code => (o.Kind, code))).GroupBy(x => x).OrderByDescending(g => g.Count()))
            sb.AppendLine(Inv, $"- {(g.Key.Kind == "chat" ? "CB01" : "AI02")} `{g.Key.code}`: {g.Count()}");
        sb.AppendLine();
        sb.AppendLine("**Theo nhóm tình huống** (tỉ lệ đạt):").AppendLine();
        foreach (var g in outcomes.SelectMany(o => o.Tags.Select(t => (t, o))).GroupBy(x => x.t).OrderBy(g => g.Key))
            sb.AppendLine(Inv, $"- `{g.Key}`: {g.Count(x => x.o.Issues.Count == 0)}/{g.Count()}");
        sb.AppendLine();
        sb.AppendLine("| Mã | Kết quả | Chi tiết |");
        sb.AppendLine("|---|---|---|");
        foreach (var o in outcomes)
        {
            var detail = string.Join("; ", o.Issues.Select(i => i.Detail));
            if (o.Issues.Count > 0 && o.Answer is { } a) detail += $" — trả lời: \"{Short(a)}\"";
            sb.AppendLine(Inv, $"| {o.Id} | {(o.Issues.Count == 0 ? "Đạt" : "Lỗi")} | {detail.Replace("|", "/")} |");
        }
        if (unknownNames.Count > 0) sb.AppendLine().AppendLine($"Tên địa điểm chuẩn không có trong CSDL (bỏ qua): {string.Join(", ", unknownNames)}.");
        return sb.ToString();
    }

    private static string Short(string s)
    {
        var one = s.ReplaceLineEndings(" ");
        return one.Length <= 160 ? one : one[..160] + "…";
    }
}
