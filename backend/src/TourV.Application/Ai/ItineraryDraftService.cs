using System.Diagnostics;
using System.Globalization;
using System.Text;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TourV.Application.Abstractions;
using TourV.Application.Common;
using TourV.Application.Itineraries;
using TourV.Application.Recommendations;
using TourV.Domain.Ai;
using TourV.Domain.Common;
using TourV.Domain.Prices;
using TourV.Domain.Places;
using TourV.Domain.Seasons;
using TourV.Domain.Trips;

namespace TourV.Application.Ai;

public enum TripPace { Relaxed = 0, Normal = 1, Packed = 2 }

/// <summary>
/// AI02 request: province, optional specific place in it, number of days, budget of the whole trip (VND), interests, an
/// optional note ("Ngày 1 đi Chợ Bến Thành..."; e-mails and phone numbers are removed before the LLM sees it) and the trip
/// purpose (daily mix of place kinds; mixed when null) and the number of people sharing the budget (1–20, 1 when not sent).
/// The app no longer sends a pace (4 places a day); it stays optional for the evaluation tool.
/// </summary>
public sealed record ItineraryDraftRequest(int ProvinceId, DateOnly StartDate, int Days, TripPace? Pace = null,
    IReadOnlyList<int>? InterestTagIds = null, long? BudgetVnd = null, string? Destination = null, string? Note = null,
    TripPurpose? Purpose = null, int PeopleCount = 1);

public sealed record DraftItemDto(Guid PlaceId, string Name, string CategoryName, double Latitude, double Longitude, string? ThumbnailUrl,
    TimeOnly Time, int StayMinutes, string? Note, string? OpeningHoursText, long? ReferencePrice);
public sealed record DraftDayDto(int Day, DateOnly Date, IReadOnlyList<DraftItemDto> Items, double Km);
/// <param name="ModelItems">Places chosen by the model.</param><param name="FilledItems">Places added by the backend to complete short days.</param>
public sealed record DraftMetaDto(string Model, int Attempts, int LatencyMs, int Removed, double KmSaved, int ModelItems, int FilledItems);
/// <param name="FocusPlace">The specific place found in TourV (always in day 1), null when not found or not asked.</param>
/// <param name="NotePlaces">Places named in the note, kept on the day the note asks for (any day when it names none).</param>
public sealed record ItineraryDraftDto(string Title, int ProvinceId, string ProvinceName, DateOnly StartDate, IReadOnlyList<DraftDayDto> Days,
    string? Summary, DraftMetaDto Meta, DraftCostDto Cost, string? FocusPlace, IReadOnlyList<NotePlaceDto> NotePlaces);

public sealed record SaveDraftItem(Guid PlaceId, TimeOnly? Time, string? Note);
public sealed record SaveDraftDay(IReadOnlyList<SaveDraftItem> Items);
/// <summary>The user edits the draft, then saves it as an Itinerary with Source = AI.</summary>
public sealed record SaveDraftRequest(string Title, DateOnly StartDate, Guid? GroupId, IReadOnlyList<SaveDraftDay> Days);

/// <summary>
/// AI02: simple RAG. The backend picks candidate places from the database (best AI01 ranking in the
/// trip area, mixed by the trip purpose), sends them to Llama with a JSON-only prompt, retries up to 2 times on invalid
/// JSON and drops every unknown placeId. Then the map decides: places are grouped into days by area (days asked in the note
/// kept), short days completed with nearby candidates, and the route optimiser orders each day with meals at meal times.
/// The result is a draft: nothing is saved here.
/// </summary>
public interface IItineraryDraftService
{
    Task<ItineraryDraftDto> DraftAsync(Guid userId, ItineraryDraftRequest request, CancellationToken ct);
    Task<ItineraryDto> SaveAsync(Guid userId, SaveDraftRequest request, CancellationToken ct);
}

public sealed class ItineraryDraftService(
    IAppDbContext db,
    ILlmClient llm,
    IPromptStore prompts,
    IRecommendationService recommendations,
    IItineraryService itineraries,
    TimeProvider clock,
    ILogger<ItineraryDraftService> logger) : IItineraryDraftService
{
    public const int MaxDays = 7;
    public const int MaxRetries = 2;
    public const int CandidateCount = 30;
    /// <summary>Ranked places read before the trip area and the purpose mix choose the candidates.</summary>
    public const int RankedPool = 300;
    /// <summary>Waiting for an opening costs as much as this many km per hour (a meal is not planned after a long wait).</summary>
    public const double WaitKmPerHour = 10;
    private static readonly TimeOnly DefaultStart = new(8, 0);
    private static readonly TimeOnly EarliestStart = new(7, 0);
    private static readonly TimeOnly LatestStart = new(9, 0);

    /// <summary>Candidates around the specific place the user typed (km).</summary>
    public const double FocusRadiusKm = 20;

    /// <summary>The app sends no pace any more: 4 places a day, 90 minutes each.</summary>
    public static int ItemsPerDay(TripPace? pace) => pace switch { TripPace.Relaxed => 3, TripPace.Packed => 5, _ => 4 };
    public static int StayMinutes(TripPace? pace) => pace switch { TripPace.Relaxed => 120, TripPace.Packed => 60, _ => 90 };

    private sealed record Candidate(string Code, Guid Id, string Name, string Category, string CategoryCode, double Lat, double Lng,
        string? Hours, string? Thumb, string? HoursJson, long? Price);

    private sealed record Focus(Guid Id, string Name, double Lat, double Lng);

    private sealed record PlaceRow(Guid Id, string Name, string Category, string CategoryCode, double Lat, double Lng, string? OpeningHoursText,
        string? OpeningHours, string? Thumb, string SearchName = "", PlaceCoverKind Cover = PlaceCoverKind.None, bool HasDescription = false,
        int RatingCount = 0, double RatingAverage = 0)
    {
        public double Quality => PlaceQuality.Score(Cover, HasDescription, OpeningHours is not null || OpeningHoursText is not null, RatingCount,
            RatingAverage, ChatPlaceFilter.IsClearName(Name, 0, false, []));
    }

    private Task<Dictionary<Guid, PlaceRow>> RowsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
        db.Places.AsNoTracking().Where(p => ids.Contains(p.Id))
            .Select(p => new PlaceRow(p.Id, p.Name, p.Category.Name, p.Category.Code, p.Location.Y, p.Location.X, p.OpeningHoursText,
                p.OpeningHours, p.CoverImageUrl, p.SearchName, p.CoverKind, p.Description != null && p.Description != "", p.RatingCount,
                p.RatingAverage))
            .ToDictionaryAsync(p => p.Id, ct);

    /// <summary>
    /// Best documented places of a kind around the trip centre (official photo, description, hours, reviews): well-known
    /// sights the AI01 pool may miss because it favours places with many reviews (chốt 13/12/2026).
    /// </summary>
    private Task<List<Guid>> NotableAsync(int provinceId, IReadOnlyList<string> categories, (double Lat, double Lng) centre, double radiusKm,
        IReadOnlyCollection<Guid> have, int count, CancellationToken ct)
    {
        var point = Geo.Point(centre.Lat, centre.Lng);
        return db.Places.AsNoTracking()
            .Where(p => p.ProvinceId == provinceId && p.Status == PlaceStatus.Approved && !p.IsDeleted && categories.Contains(p.Category.Code)
                        && p.Location.IsWithinDistance(point, radiusKm * 1000) && !have.Contains(p.Id))
            .OrderByDescending(PlaceQuality.Sql).ThenByDescending(p => p.RatingCount).ThenBy(p => p.Name)
            .Take(count).Select(p => p.Id).ToListAsync(ct);
    }

    /// <summary>"Mùa hoa dã quỳ; cảnh báo: Mùa mưa bão" — seasons of the province during the trip months, or "không có".</summary>
    private async Task<string> SeasonTextAsync(int provinceId, DateOnly start, int days, CancellationToken ct)
    {
        var months = TripWhen.Months(start, days);
        var seasons = (await db.Seasons.AsNoTracking().Where(s => s.IsActive && s.ProvinceId == provinceId)
                .Select(s => new { s.Name, s.Kind, s.StartMonth, s.EndMonth }).ToListAsync(ct))
            .Where(s => months.Any(m => SeasonCalendar.Covers(s.StartMonth, s.EndMonth, m))).ToList();
        if (seasons.Count == 0) return "không có dữ liệu mùa cho thời gian này";
        var good = seasons.Where(s => s.Kind != SeasonKind.Hazard).Select(s => s.Name).ToList();
        var hazard = seasons.Where(s => s.Kind == SeasonKind.Hazard).Select(s => s.Name).ToList();
        return string.Join("; ", new[] { good.Count > 0 ? string.Join(", ", good) : null,
            hazard.Count > 0 ? "cảnh báo: " + string.Join(", ", hazard) + " (ưu tiên điểm trong nhà, tránh biển và đường đèo)" : null }.Where(x => x is not null));
    }

    /// <summary>
    /// Best rated places of a group's categories around the trip centre, for a kind the AI01 ranking brought too few of
    /// (its pool favours places with many reviews, often restaurants and hotels).
    /// </summary>
    private Task<List<Guid>> TopUpAsync(int provinceId, IReadOnlyList<string> categories, (double Lat, double Lng) centre, double radiusKm,
        IReadOnlyCollection<Guid> have, int count, CancellationToken ct)
    {
        var point = Geo.Point(centre.Lat, centre.Lng);
        return db.Places.AsNoTracking()
            .Where(p => p.ProvinceId == provinceId && p.Status == PlaceStatus.Approved && !p.IsDeleted && categories.Contains(p.Category.Code)
                        && p.Location.IsWithinDistance(point, radiusKm * 1000) && !have.Contains(p.Id))
            .OrderByDescending(p => p.RatingCount * p.RatingAverage + p.Images.Count()).ThenBy(p => p.Name)
            .Take(count).Select(p => p.Id).ToListAsync(ct);
    }

    /// <summary>The specific place typed by the user, searched by name (without accents) in the province.</summary>
    private async Task<Focus?> FindFocusAsync(int provinceId, string? destination, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(destination)) return null;
        var key = TextNormalizer.ForSearch(destination);
        if (key.Length < 2) return null;
        return await db.Places.AsNoTracking()
            .Where(p => p.ProvinceId == provinceId && p.Status == PlaceStatus.Approved && !p.Category.IsEmergency
                        && (p.SearchName.Contains(key) || (p.SearchAliases != null && p.SearchAliases.Contains(key))))
            .OrderByDescending(p => p.SearchName == key).ThenByDescending(p => p.RatingCount).ThenBy(p => p.Name)
            .Select(p => new Focus(p.Id, p.Name, p.Location.Y, p.Location.X))
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>Places of the province whose name (or other name) is written in the note, pinned to the day it asks for.</summary>
    private async Task<IReadOnlyList<NotePlaceDto>> FindNotePlacesAsync(int provinceId, string? note, DateOnly start, int days,
        CancellationToken ct)
    {
        var key = TextNormalizer.ForSearch(note);
        if (key.Length < TripNote.MinNameLength) return [];
        // Names contained in the note are found by SQL; places with other names (OSM alt_name, a few) are checked in memory.
        var rows = await db.Places.AsNoTracking()
            .Where(p => p.ProvinceId == provinceId && p.Status == PlaceStatus.Approved && !p.Category.IsEmergency
                        && ((p.SearchName.Length >= TripNote.MinNameLength && key.Contains(p.SearchName)) || p.SearchAliases != null))
            .Select(p => new { p.Id, p.Name, p.SearchName, p.SearchAliases, p.RatingCount })
            .ToListAsync(ct);
        return TripNote.FindPlaces(note, rows.Select(r => new NoteCandidate(r.Id, r.Name,
                [r.SearchName, .. (r.SearchAliases ?? string.Empty).Split(" | ", StringSplitOptions.RemoveEmptyEntries)], r.RatingCount)),
            start, days);
    }

    private Task<Dictionary<Guid, long>> ReferencePricesAsync(IReadOnlyDictionary<Guid, string> categoryOf, CancellationToken ct) =>
        ReferencePrices.ForPlacesAsync(db, categoryOf, VietnamTime.Today(clock), ct);

    private static string Vnd(long value) => value.ToString("N0", CultureInfo.GetCultureInfo("vi-VN")) + " đ";

    public async Task<ItineraryDraftDto> DraftAsync(Guid userId, ItineraryDraftRequest request, CancellationToken ct)
    {
        using var rateLease = await AiRateLimit.AcquireAsync(db, userId, AiKinds.Itinerary, clock, ct);

        var province = await db.Provinces.AsNoTracking().FirstOrDefaultAsync(p => p.Id == request.ProvinceId, ct)
                       ?? throw AppException.NotFound(Messages.ProvinceNotFound);

        // RAG: candidates come from our database, ranked by the AI01 formula for this user; around the specific place if any.
        var focus = await FindFocusAsync(province.Id, request.Destination, ct);
        // Keep line breaks when extracting pinned places so multi-line notes split sentences accurately; collapse to one line for the prompt.
        var redactedNote = TripNote.RedactPii(request.Note);
        var note = TripNote.Clean(request.Note);
        var pins = (await FindNotePlacesAsync(province.Id, redactedNote, request.StartDate, request.Days, ct)).Where(p => p.PlaceId != focus?.Id).ToList();
        var pinned = pins.Select(p => p.PlaceId).ToHashSet();
        var mix = TripMix.For(request.Purpose, ItemsPerDay(request.Pace));
        // Hard filter from the note: "không ăn hải sản", "tránh bảo tàng" (places the note names are kept).
        var avoid = TripAvoid.Phrases(redactedNote);
        var avoidKinds = TripAvoid.Categories(avoid);
        var area = focus is null
            ? new RecommendationQuery { ProvinceId = province.Id, Limit = CandidateCount }
            : new RecommendationQuery { ProvinceId = province.Id, Lat = focus.Lat, Lng = focus.Lng, RadiusKm = FocusRadiusKm, Limit = CandidateCount };
        var ids = (await recommendations.RankAsync(userId, area, RankedPool, ct, excludeOverride: [])).Select(r => r.PlaceId).ToList();
        if (focus is not null && ids.Count < RankedPool / 2) // few places near it: complete with the rest of the province
        {
            var more = await recommendations.RankAsync(userId, new RecommendationQuery { ProvinceId = province.Id, Limit = CandidateCount },
                RankedPool, ct, excludeOverride: []);
            ids.AddRange(more.Select(m => m.PlaceId).Where(id => !ids.Contains(id)));
        }
        // The focus place is always p1, places named in the note come right after it: both are always sent to the model.
        bool Asked(Guid id) => id == focus?.Id || pinned.Contains(id);
        ids.RemoveAll(Asked);
        var asked = (focus is null ? [] : new List<Guid> { focus.Id }).Concat(pins.Select(p => p.PlaceId)).ToList();
        var rows = await RowsAsync(ids.Concat(asked).ToList(), ct);
        bool Visited(Guid id) => rows.ContainsKey(id) && mix.GroupOf(rows[id].CategoryCode) is not null
                                 && !avoidKinds.Contains(rows[id].CategoryCode) && !TripAvoid.Excludes(rows[id].SearchName, avoid);

        // The map: keep the trip in one area around the specific place (or where good places are densest) and the note's places.
        var radius = TripArea.RadiusKm(request.Days);
        var centres = asked.Where(rows.ContainsKey).Select(id => (rows[id].Lat, rows[id].Lng)).ToList();
        var centre = focus is not null ? (focus.Lat, focus.Lng) : TripArea.DensestCentre(ids.Where(Visited).Select(id => (rows[id].Lat, rows[id].Lng)).ToList());
        if (focus is null && centre is { } densest)
        {
            centres.Insert(0, densest);
            // Ranked again inside the area: the province-wide pool holds few of its places when the province is large.
            var local = await recommendations.RankAsync(userId,
                new RecommendationQuery { ProvinceId = province.Id, Lat = densest.Lat, Lng = densest.Lng, RadiusKm = radius, Limit = CandidateCount },
                RankedPool, ct, excludeOverride: []);
            ids = local.Select(r => r.PlaceId).Where(id => !Asked(id)).Concat(ids).Distinct().ToList();
        }
        // Position in the AI01 ranking (personal), blended below with data quality.
        var rankIndex = ids.Select((id, i) => (id, i)).GroupBy(x => x.id).ToDictionary(g => g.Key, g => g.First().i);
        var rankCount = ids.Count;
        // Each kind of the purpose's mix needs places: top up a kind the ranking brought too few of.
        if (centre is { } c0)
        {
            foreach (var (group, perDayCount) in mix.PerDay)
            {
                var missing = (int)Math.Ceiling(perDayCount * request.Days * 1.5) + 1
                              - ids.Count(id => rows.TryGetValue(id, out var r) && mix.GroupOf(r.CategoryCode) == group);
                if (missing > 0)
                    ids.AddRange(await TopUpAsync(province.Id, mix.CategoriesOf(group), c0, radius, ids.Concat(asked).ToList(), missing, ct));
                foreach (var (id, row) in await RowsAsync(ids.Where(id => !rows.ContainsKey(id)).ToList(), ct)) rows[id] = row;
            }
        }
        else foreach (var (id, row) in await RowsAsync(ids.Where(id => !rows.ContainsKey(id)).ToList(), ct)) rows[id] = row;
        // Notable places of each kind of the mix in the trip area, then every place ordered by quality + personal rank.
        if (centre is { } c1)
        {
            foreach (var (group, perDayCount) in mix.PerDay)
                ids.AddRange(await NotableAsync(province.Id, mix.CategoriesOf(group), c1, radius, ids.Concat(asked).ToList(),
                    perDayCount * request.Days * 2 + 2, ct));
            foreach (var (id, row) in await RowsAsync(ids.Where(id => !rows.ContainsKey(id)).ToList(), ct)) rows[id] = row;
        }
        ids = ids.Distinct().OrderByDescending(id => rows.TryGetValue(id, out var r)
            ? PlaceQuality.Blend(r.Quality, rankIndex.TryGetValue(id, out var i) ? i : null, rankCount) : -1).ToList();
        var prices = await ReferencePricesAsync(rows.ToDictionary(r => r.Key, r => r.Value.CategoryCode), ct);
        // Kinds the purpose does not visit (lodging: a day plan does not tour hotels), places whose reference price alone is
        // above one day of budget, and museum exhibits mapped as separate attractions at the same spot are not proposed.
        var ranked = TripArea.DropNearDuplicates(
            ids.Where(Visited)
                .Where(id => TripBudget.Affordable(prices.TryGetValue(id, out var p) ? p : null, request.BudgetVnd, request.Days, request.PeopleCount))
                .ToList(),
            id => (rows[id].Lat, rows[id].Lng), id => mix.GroupOf(rows[id].CategoryCode) is not (TripMix.Food or TripMix.Cafe));
        var inArea = TripArea.Within(ranked, id => (rows[id].Lat, rows[id].Lng), centres, radius,
            mix.PerDay.Values.Sum() * request.Days + 4);
        var composed = mix.Compose(inArea.Select(id => (id, rows[id].CategoryCode)).ToList(), request.Days, CandidateCount - asked.Count);
        var candidates = asked.Where(rows.ContainsKey).Concat(composed)
            .Select((id, i) =>
            {
                var r = rows[id];
                return new Candidate($"p{i + 1}", id, r.Name, r.Category, r.CategoryCode, r.Lat, r.Lng, r.OpeningHoursText, r.Thumb,
                    r.OpeningHours, prices.TryGetValue(id, out var price) ? price : null);
            }).ToList();
        if (candidates.Count < 2) throw AppException.BadRequest("ai_not_enough_places", Messages.AiNotEnoughPlaces);
        var byCode = candidates.ToDictionary(c => c.Code, StringComparer.OrdinalIgnoreCase);
        // Places of the trip area not sent to the model: the backend may use them to complete a day (never the model).
        var inPrompt = candidates.Select(c => c.Id).ToHashSet();
        if (AiTrace.Current is { } trace)
        {
            trace.Candidates.AddRange(candidates.Select(c => c.Id));
            foreach (var id in inPrompt) if (prices.TryGetValue(id, out var price)) trace.Prices[id] = price;
            trace.ModelCalled = true;
        }
        var spare = inArea.Where(id => !inPrompt.Contains(id)).Select((id, i) =>
        {
            var r = rows[id];
            return new Candidate($"x{i + 1}", id, r.Name, r.Category, r.CategoryCode, r.Lat, r.Lng, r.OpeningHoursText, r.Thumb, r.OpeningHours,
                prices.TryGetValue(id, out var price) ? price : null);
        }).ToList();
        var known = candidates.Concat(spare).ToDictionary(c => c.Code, StringComparer.OrdinalIgnoreCase);
        var codeOf = candidates.ToDictionary(c => c.Id, c => c.Code);
        var pinCodes = pins.Where(p => codeOf.ContainsKey(p.PlaceId)).Select(p => (Code: codeOf[p.PlaceId], p.Day)).ToList();

        var interestIds = request.InterestTagIds is { Count: > 0 } chosen
            ? chosen
            : await db.UserInterests.Where(i => i.UserId == userId).Select(i => i.TagId).ToListAsync(ct);
        var interests = await db.Tags.Where(t => interestIds.Contains(t.Id)).OrderBy(t => t.DisplayOrder).Select(t => t.Name).ToListAsync(ct);

        // Never ask for more places than the list has.
        var perDay = Math.Max(1, Math.Min(mix.PerDay.Values.Sum(), candidates.Count / request.Days));
        var destination = TripNote.RedactPii(request.Destination)?.ReplaceLineEndings(" ").Trim();
        var values = new Dictionary<string, string>
        {
            ["province"] = province.Name,
            ["days"] = request.Days.ToString(CultureInfo.InvariantCulture),
            ["budget"] = request.BudgetVnd is { } budget
                ? request.PeopleCount > 1
                    ? $"{Vnd(budget)} cho cả chuyến của {request.PeopleCount} người (khoảng {Vnd(TripBudget.PerPersonPerDay(budget, request.Days, request.PeopleCount)!.Value)} mỗi người mỗi ngày)"
                    : $"{Vnd(budget)} cho cả chuyến (khoảng {Vnd(budget / request.Days)} mỗi ngày)"
                : "không giới hạn",
            ["people"] = request.PeopleCount.ToString(CultureInfo.InvariantCulture),
            ["focus"] = focus is not null
                ? $"{focus.Name} (mã p1), bắt buộc có trong ngày 1"
                : string.IsNullOrEmpty(destination) ? "không nêu" : $"{destination} (không có trong danh sách, hãy chọn các địa điểm gần hoặc liên quan nhất)",
            ["itemsPerDay"] = perDay.ToString(CultureInfo.InvariantCulture),
            ["totalItems"] = (perDay * request.Days).ToString(CultureInfo.InvariantCulture),
            ["interests"] = interests.Count == 0 ? "không nêu" : string.Join(", ", interests),
            ["purpose"] = TripMixText.Purpose(mix.Purpose),
            ["dayPlan"] = TripMixText.DayPlan(mix),
            ["note"] = note ?? "không có",
            ["pins"] = pins.Count == 0
                ? "không có"
                : string.Join("; ", pins.Where(p => codeOf.ContainsKey(p.PlaceId))
                    .Select(p => $"{p.Name} (mã {codeOf[p.PlaceId]}): {(p.Day is { } d ? $"ngày {d}" : "ngày nào cũng được")}")),
            ["places"] = PlaceList(candidates),
            ["when"] = TripWhen.Dates(request.StartDate, request.Days),
            ["today"] = VietnamTime.Today(clock).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
            ["season"] = await SeasonTextAsync(province.Id, request.StartDate, request.Days, ct),
            ["avoid"] = avoid.Count == 0 ? "không có" : string.Join(", ", avoid),
        };
        var system = PromptTemplate.Fill(prompts.Get("itinerary-system"), values);
        var messages = new List<LlmMessage> { LlmMessage.User(PromptTemplate.Fill(prompts.Get("itinerary-user"), values)) };

        var watch = Stopwatch.StartNew();
        var log = new AiRequestLog { UserId = userId, Kind = AiKinds.Itinerary };
        ParsedItinerary? parsed = null;
        ParsedItinerary? best = null;
        try
        {
            for (var attempt = 1; attempt <= MaxRetries + 1; attempt++)
            {
                log.Attempts = attempt;
                var reply = await llm.CompleteAsync(system, messages, ct);
                log.Model = reply.Model;
                parsed = ItineraryJsonParser.Parse(reply.Text, byCode.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase), request.Days);
                if (attempt == 1) log.JsonValidFirstTry = parsed.Success;
                // Post-check: valid JSON with too few places is asked again (small models copy the shape of the example).
                var error = parsed.Success ? MissingPlaces(parsed, request.Days, perDay) : parsed.Error;
                static int ValidCount(ParsedItinerary p) => p.Days.Sum(d => d.Items.Count);
                if (parsed.Success && (best is null || ValidCount(parsed) > ValidCount(best))) best = parsed;
                if (error is null) break;
                // Retry with the error in the prompt (at most 2 retries).
                messages.Add(LlmMessage.Assistant(reply.Text.Length > 4000 ? reply.Text[..4000] : reply.Text));
                messages.Add(LlmMessage.User(PromptTemplate.Fill(prompts.Get("itinerary-retry"),
                    new Dictionary<string, string>(values) { ["error"] = error })));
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
            logger.LogWarning(ex, "LLM call failed");
            log.Error = Truncate(ex.Message);
            await SaveLogAsync(log, watch);
            throw new AppException(503, "ai_unavailable", Messages.AiUnavailable);
        }

        // The fullest valid answer is kept, even if it is still short after the retries (it is only a draft).
        var lastError = parsed?.Error;
        parsed = best;
        if (parsed is not { Success: true })
        {
            log.Error = Truncate(lastError ?? "no valid JSON");
            await SaveLogAsync(log, watch);
            throw new AppException(502, "ai_no_valid_plan", Messages.AiNoValidPlan);
        }
        log.Success = true;
        log.ItemsReturned = parsed.Returned;
        log.ItemsRemoved = parsed.Removed;
        // Count the places chosen by the model before the backend injects missing focus/pinned places.
        var modelCodes = parsed.Days.SelectMany(d => d.Items).Select(i => i.PlaceCode).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var modelItems = modelCodes.Count;
        // The place the user asked for is always in the plan (day 1), even if the model left it out.
        if (focus is not null) parsed = WithFocusFirst(parsed, "p1");
        // Places named in the note are moved to (or added on) the day the note asks for.
        parsed = WithPins(parsed, pinCodes, request.Days);
        var picked = parsed.Days.SelectMany(d => d.Items).DistinctBy(i => i.PlaceCode, StringComparer.OrdinalIgnoreCase).ToList();
        var noteOf = picked.ToDictionary(i => i.PlaceCode, i => i.Note, StringComparer.OrdinalIgnoreCase);
        var timeOf = picked.ToDictionary(i => i.PlaceCode, i => i.Time, StringComparer.OrdinalIgnoreCase);

        // The map decides the days: places close together share a day, with the purpose's mix; days asked by the user stay.
        var fixedDay = pinCodes.Where(p => p.Day is >= 1 && p.Day <= request.Days)
            .ToDictionary(p => p.Code, p => p.Day!.Value, StringComparer.OrdinalIgnoreCase);
        if (focus is not null) fixedDay["p1"] = 1;
        PlanPlace Plan(Candidate c) => new(c.Code, c.Lat, c.Lng, mix.GroupOf(c.CategoryCode), fixedDay.TryGetValue(c.Code, out var d) ? d : null);
        // The purpose's mix is kept by the backend (a small model often picks only cafés): extra places of a kind go,
        // Fill below brings the missing kinds from the nearby candidates. The specific place and the note's places stay.
        var keep = pinCodes.Select(p => p.Code).Concat(focus is null ? [] : ["p1"]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var mixed = DayPlanner.Trim(picked.Select(i => Plan(byCode[i.PlaceCode])).ToList(), request.Days, mix, keep);
        var grouped = DayPlanner.Regroup(mixed, request.Days, mix);
        // Days still short after the retries are completed with the nearest unused candidates, noted as such.
        var planned = DayPlanner.Fill(grouped, candidates.Concat(spare).Select(Plan).ToList(), perDay, mix);
        // Places the model did not pick (including focus/pins injected by the backend and DayPlanner.Fill additions).
        var filled = planned.Sum(d => d.Count(code => !modelCodes.Contains(code)));
        string Kinds(IEnumerable<string> codes) => string.Join(", ", codes.GroupBy(c => mix.GroupOf(known[c].CategoryCode) ?? "other")
            .Select(g => $"{g.Key} {g.Count()}"));
        logger.LogInformation("AI02 mix {Purpose}: ranked {Ranked}, in area {InArea}, candidates [{Candidates}], model [{Model}], kept [{Kept}], final [{Final}]",
            mix.Purpose, ranked.Count, inArea.Count, Kinds(candidates.Select(c => c.Code)), Kinds(picked.Select(i => i.PlaceCode)),
            Kinds(mixed.Select(p => p.Code)), Kinds(planned.SelectMany(d => d)));

        // Route optimisation of every day (Haversine x 1.3, 25 km/h, opening hours, meals at lunch or dinner time).
        var stay = StayMinutes(request.Pace);
        var days = new List<DraftDayDto>();
        double kmSaved = 0;
        for (var d = 1; d <= request.Days; d++)
        {
            var codes = planned[d - 1];
            var date = request.StartDate.AddDays(d - 1);
            var stops = codes.Select(code => known[code])
                .Select(c => new RouteStop(c.Id, c.Name, c.Lat, c.Lng, stay, WeeklyOpeningHours.FromJson(c.HoursJson))).ToList();
            var isFood = codes.Select(code => known[code].CategoryCode == "food").ToList();
            // The day starts at the model's first time, kept between 07:00 and 09:00.
            var times = codes.Select(code => timeOf.GetValueOrDefault(code)).OfType<TimeOnly>().ToList();
            var start = times.Count == 0 ? DefaultStart : times.Min() < EarliestStart ? EarliestStart : times.Min() > LatestStart ? LatestStart : times.Min();
            var route = MealTimes.PlanDay(stops, isFood, date.ToDateTime(start), WaitKmPerHour);
            // Meal times (lunch 10:30-14:00, dinner 17:00-21:00) can make the day a little longer than the model's order:
            // that day saved nothing, it does not count as a negative saving.
            kmSaved += Math.Max(0, route.KmSaved);
            var items = route.Schedule.Select(s =>
            {
                var c = codes.Select(code => known[code]).First(x => x.Id == s.Id);
                var note = noteOf.TryGetValue(c.Code, out var n) ? n : Messages.AiFilledNote;
                return new DraftItemDto(c.Id, c.Name, c.Category, c.Lat, c.Lng, c.Thumb, TimeOnly.FromDateTime(s.Arrival), stay, note, c.Hours,
                    c.Price);
            }).ToList();
            days.Add(new DraftDayDto(d, date, items, route.KmAfter));
        }

        await SaveLogAsync(log, watch);
        logger.LogInformation("AI02 draft: {Province}, {Days} days, model {Model}, {Attempts} attempts, {Ms} ms, removed {Removed}",
            province.Name, request.Days, log.Model, log.Attempts, log.LatencyMs, log.ItemsRemoved);
        // Reference cost summed here from community medians: the model never gives the total.
        var cost = TripBudget.Summarise(days.SelectMany(d => d.Items).Select(i => i.ReferencePrice).ToList(), request.BudgetVnd, request.PeopleCount);
        // The backend changed the model's plan (Fill, the map, the mix): its summary may name places that are gone.
        var modelPlan = parsed.Days.SelectMany(d => d.Items.Select(i => (i.PlaceCode, d.Day)));
        var finalPlan = planned.SelectMany((codes, i) => codes.Select(code => (code, i + 1)));
        var summary = TripSummary.Changed(modelPlan, finalPlan) || string.IsNullOrWhiteSpace(parsed.Summary)
            ? TripSummary.Build(province.Name, days.Select(d => (IReadOnlyList<string>)d.Items.Select(i => i.Name).ToList()).ToList())
            : parsed.Summary;
        logger.LogInformation("AI02 retrieval: note avoid {Avoid} phrases, pins {Pins}, focus {Focus}, summary rebuilt {Rebuilt}",
            avoid.Count, pins.Count, focus is not null, !ReferenceEquals(summary, parsed.Summary));
        return new ItineraryDraftDto(Messages.AiDraftTitle(province.Name, request.Days), province.Id, province.Name, request.StartDate,
            days, summary,
            new DraftMetaDto(log.Model, log.Attempts, log.LatencyMs, log.ItemsRemoved, Math.Round(kmSaved, 2), modelItems, filled),
            cost, focus?.Name, pins);
    }

    /// <summary>
    /// Every place named in the note ends up in the plan: on the day it asks for (moved there if the model put it elsewhere),
    /// or, without a day, on the shortest day when the model left it out. The route optimiser then orders each day.
    /// </summary>
    internal static ParsedItinerary WithPins(ParsedItinerary parsed, IReadOnlyList<(string Code, int? Day)> pins, int days)
    {
        if (pins.Count == 0) return parsed;
        var list = Enumerable.Range(1, days)
            .Select(d => (parsed.Days.FirstOrDefault(x => x.Day == d)?.Items ?? []).ToList()).ToList();
        var added = 0;
        foreach (var (code, day) in pins)
        {
            var at = list.FindIndex(items => items.Any(i => string.Equals(i.PlaceCode, code, StringComparison.OrdinalIgnoreCase)));
            if (day is { } wanted and >= 1 && wanted <= days)
            {
                if (at == wanted - 1) continue;
                ParsedItem item;
                if (at >= 0)
                {
                    item = list[at].First(i => string.Equals(i.PlaceCode, code, StringComparison.OrdinalIgnoreCase));
                    list[at].Remove(item);
                }
                else
                {
                    item = new ParsedItem(code, null, null);
                    added++;
                }
                list[wanted - 1].Add(item);
            }
            else if (at < 0)
            {
                list.MinBy(items => items.Count)!.Add(new ParsedItem(code, null, null));
                added++;
            }
        }
        return parsed with
        {
            Days = list.Select((items, i) => new ParsedDay(i + 1, items)).ToList(),
            Returned = parsed.Returned + added,
        };
    }

    /// <summary>Puts the focus place at the start of day 1 when the model did not use it anywhere.</summary>
    internal static ParsedItinerary WithFocusFirst(ParsedItinerary parsed, string code)
    {
        if (parsed.Days.Any(d => d.Items.Any(i => string.Equals(i.PlaceCode, code, StringComparison.OrdinalIgnoreCase)))) return parsed;
        var days = parsed.Days.ToList();
        var first = days.FirstOrDefault(d => d.Day == 1);
        var item = new ParsedItem(code, null, null);
        if (first is null) days.Insert(0, new ParsedDay(1, [item]));
        else days[days.IndexOf(first)] = first with { Items = first.Items.Prepend(item).ToList() };
        return parsed with { Days = days, Returned = parsed.Returned + 1 };
    }

    public Task<ItineraryDto> SaveAsync(Guid userId, SaveDraftRequest request, CancellationToken ct) =>
        itineraries.CreateWithDaysAsync(userId, request.Title, request.StartDate, request.GroupId, ItinerarySource.Ai,
            request.Days.Select(d => new NewDayItems(d.Items.Select(i => new AddItemRequest(i.PlaceId, i.Time, null, i.Note)).ToList(), null)).ToList(),
            ct);

    /// <summary>Null when every day has enough places (one less than asked is tolerated), else the reason for the retry.</summary>
    internal static string? MissingPlaces(ParsedItinerary parsed, int days, int perDay)
    {
        var minimum = Math.Max(1, perDay - 1);
        var counts = Enumerable.Range(1, days).Select(d => parsed.Days.FirstOrDefault(x => x.Day == d)?.Items.Count ?? 0).ToList();
        return counts.All(c => c >= minimum)
            ? null
            : $"Lịch trình chưa đủ: cần đúng {days} ngày, mỗi ngày {perDay} địa điểm khác nhau trong danh sách; " +
              $"phản hồi trước có {string.Join(", ", counts.Select((c, i) => $"ngày {i + 1}: {c}"))} địa điểm hợp lệ.";
    }

    /// <summary>One line per candidate: code | name | category | lat,lng | opening hours | reference price.</summary>
    private static string PlaceList(IEnumerable<Candidate> candidates)
    {
        var sb = new StringBuilder();
        foreach (var c in candidates)
            sb.Append(c.Code).Append(" | ").Append(c.Name).Append(" | ").Append(c.Category).Append(" | ")
                .Append(c.Lat.ToString("F4", CultureInfo.InvariantCulture)).Append(',').Append(c.Lng.ToString("F4", CultureInfo.InvariantCulture))
                .Append(" | ").Append(c.Hours ?? PromptTemplate.NoData)
                .Append(" | ").Append(c.Price is { } price ? "khoảng " + Vnd(price) : PromptTemplate.NoData).Append('\n');
        return sb.ToString().TrimEnd();
    }

    private async Task SaveLogAsync(AiRequestLog log, Stopwatch watch)
    {
        log.LatencyMs = (int)watch.ElapsedMilliseconds;
        db.AiRequestLogs.Add(log);
        await db.SaveChangesAsync(CancellationToken.None);
    }

    private static string? Truncate(string? s) => s is null ? null : s.Length <= 500 ? s : s[..500];
}

internal sealed class ItineraryDraftRequestValidator : AbstractValidator<ItineraryDraftRequest>
{
    public ItineraryDraftRequestValidator()
    {
        RuleFor(x => x.Days).InclusiveBetween(1, ItineraryDraftService.MaxDays).WithMessage(Messages.AiDays(ItineraryDraftService.MaxDays));
        RuleFor(x => x.Pace).IsInEnum().When(x => x.Pace is not null);
        RuleFor(x => x.Purpose).IsInEnum().When(x => x.Purpose is not null);
        RuleFor(x => x.BudgetVnd).InclusiveBetween(TripBudget.MinBudget, TripBudget.MaxBudget).When(x => x.BudgetVnd is not null)
            .WithMessage(Messages.AiBudgetRange);
        RuleFor(x => x.PeopleCount).InclusiveBetween(TripBudget.MinPeople, TripBudget.MaxPeople)
            .WithMessage(Messages.AiPeopleRange(TripBudget.MinPeople, TripBudget.MaxPeople));
        RuleFor(x => x.Destination).MaximumLength(100).WithMessage(Messages.AiDestinationTooLong);
        RuleFor(x => x.Note).MaximumLength(TripNote.MaxLength).WithMessage(Messages.AiNoteTooLong(TripNote.MaxLength));
        RuleFor(x => x.ProvinceId).GreaterThan(0).WithMessage(Messages.ProvinceNotFound);
    }
}

internal sealed class SaveDraftRequestValidator : AbstractValidator<SaveDraftRequest>
{
    public SaveDraftRequestValidator()
    {
        RuleFor(x => x.Title).NotEmpty().WithMessage(Messages.ItineraryTitleRequired).MaximumLength(Itinerary.TitleMaxLength);
        RuleFor(x => x.Days).NotNull().Must(d => d.Count is >= 1 and <= Itinerary.MaxDays).WithMessage(Messages.ItineraryDays(Itinerary.MaxDays));
    }
}
