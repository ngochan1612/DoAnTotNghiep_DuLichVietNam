using FluentValidation;
using Microsoft.EntityFrameworkCore;
using TourV.Application.Abstractions;
using TourV.Application.Common;
using TourV.Application.Social;
using TourV.Domain.Common;
using TourV.Domain.Places;
using TourV.Domain.Seasons;
using TourV.Domain.Social;

namespace TourV.Application.Seasons;

public sealed record SeasonPlaceDto(Guid Id, string Name, string CategoryName, string? ThumbnailUrl, double Latitude, double Longitude);

/// <summary>MU01 calendar item. Months are 1-12 (may wrap: 11..2). CurrentStatus comes from recent visitor reports (MU04).</summary>
public sealed record SeasonSummaryDto(
    Guid Id, string Name, SeasonKind Kind, int ProvinceId, string ProvinceName, int StartMonth, int EndMonth, bool InSeason,
    int MonthsUntilStart, string? CoverImageUrl, int PlaceCount, bool Following, SeasonStatus? CurrentStatus);

public sealed record SeasonReportDto(Guid Id, UserSummaryDto User, SeasonStatus Status, string? Note, string? ImageUrl, DateOnly ObservedOn,
    DateTime CreatedAt, bool IsMine);

/// <summary>MU03: details, places, the latest visitor reports and the counts of the last 14 days.</summary>
public sealed record SeasonDetailDto(
    SeasonSummaryDto Season, string? Description, string? Tips, string? SourceUrl, string? SourceNote, DateTime? VerifiedAt,
    IReadOnlyList<SeasonPlaceDto> Places, IReadOnlyList<SeasonReportDto> Reports, IReadOnlyDictionary<SeasonStatus, int> RecentStatusCounts,
    int FollowerCount);

/// <summary>MU02: one marker of the season map.</summary>
public sealed record SeasonMapPointDto(Guid SeasonId, string SeasonName, SeasonKind Kind, Guid PlaceId, string PlaceName, double Latitude, double Longitude);

public sealed record SeasonQuery(int? Month = null, int? ProvinceId = null, SeasonKind? Kind = null, bool Following = false);

/// <summary>AI01 tab strip "Đang vào mùa đẹp tháng này": a province and its best non-hazard season covering this month.</summary>
public sealed record InSeasonProvinceDto(int ProvinceId, string ProvinceName, Guid SeasonId, string SeasonName, SeasonKind Kind,
    string? CoverImageUrl, bool Verified);

/// <summary>Season row used to pick the in-season provinces (pure, unit-tested).</summary>
public sealed record InSeasonCandidate(Guid SeasonId, string SeasonName, SeasonKind Kind, int ProvinceId, string ProvinceName,
    int StartMonth, int EndMonth, DateTime? VerifiedAt, int PlaceCount, string? CoverImageUrl);

public static class InSeasonProvinces
{
    public const int DefaultLimit = 5;
    public const int MaxLimit = 34;

    /// <summary>
    /// Provinces with an active non-hazard season covering <paramref name="month"/>; provinces in a hazard season this month are left out.
    /// One season per province (verified first, then more places, then name); provinces ordered the same way, then by name.
    /// </summary>
    public static IReadOnlyList<InSeasonProvinceDto> Pick(IEnumerable<InSeasonCandidate> seasons, int month, int limit)
    {
        var covering = seasons.Where(s => SeasonCalendar.Covers(s.StartMonth, s.EndMonth, month)).ToList();
        var hazardProvinces = covering.Where(s => s.Kind == SeasonKind.Hazard).Select(s => s.ProvinceId).ToHashSet();
        return covering
            .Where(s => s.Kind != SeasonKind.Hazard && !hazardProvinces.Contains(s.ProvinceId))
            .GroupBy(s => s.ProvinceId)
            .Select(g => g.OrderByDescending(s => s.VerifiedAt.HasValue).ThenByDescending(s => s.PlaceCount)
                .ThenBy(s => s.SeasonName, StringComparer.Ordinal).First())
            .OrderByDescending(s => s.VerifiedAt.HasValue)
            .ThenByDescending(s => s.PlaceCount)
            .ThenBy(s => s.ProvinceName, StringComparer.Ordinal)
            .Take(Math.Clamp(limit, 1, MaxLimit))
            .Select(s => new InSeasonProvinceDto(s.ProvinceId, s.ProvinceName, s.SeasonId, s.SeasonName, s.Kind, s.CoverImageUrl,
                s.VerifiedAt.HasValue))
            .ToList();
    }
}

public sealed record CreateSeasonReportRequest(SeasonStatus Status, string? Note, string? ImageUrl, DateOnly? ObservedOn);

public interface ISeasonService
{
    Task<IReadOnlyList<SeasonSummaryDto>> CalendarAsync(Guid? viewer, SeasonQuery query, CancellationToken ct);
    Task<SeasonDetailDto> GetAsync(Guid? viewer, Guid id, CancellationToken ct);
    /// <summary>Seasons of a place (MU03 on the place page) and the hazard seasons of its province this month (MU06).</summary>
    Task<IReadOnlyList<SeasonSummaryDto>> OfPlaceAsync(Guid? viewer, Guid placeId, CancellationToken ct);
    /// <summary>MU06: hazard seasons of these provinces covering any of these months (itinerary warnings).</summary>
    Task<IReadOnlyList<SeasonSummaryDto>> HazardsAsync(IReadOnlyCollection<int> provinceIds, IReadOnlyCollection<int> months, CancellationToken ct);
    Task<IReadOnlyList<SeasonMapPointDto>> MapAsync(int? month, CancellationToken ct);
    /// <summary>AI01 tab: provinces whose non-hazard seasons cover this month (Vietnam time), verified seasons first.</summary>
    Task<IReadOnlyList<InSeasonProvinceDto>> InSeasonProvincesAsync(int? limit, CancellationToken ct);
    Task<SeasonReportDto> ReportAsync(Guid userId, Guid seasonId, CreateSeasonReportRequest request, CancellationToken ct);
    Task DeleteReportAsync(Guid userId, Guid reportId, CancellationToken ct);
    Task<SeasonSummaryDto> FollowAsync(Guid userId, Guid seasonId, bool follow, CancellationToken ct);
    /// <summary>MU05 job: tells followers that their season has started (once a year). Returns how many were notified.</summary>
    Task<int> NotifySeasonStartsAsync(CancellationToken ct);
}

public sealed class SeasonService(IAppDbContext db, IMediaStorage media, INotificationService notifications, TimeProvider clock) : ISeasonService
{
    private int ThisMonth => VietnamTime.Today(clock).Month;

    private IQueryable<Season> Active => db.Seasons.AsNoTracking().Where(s => s.IsActive);

    private async Task<List<SeasonSummaryDto>> SummariesAsync(IQueryable<Season> seasons, Guid? viewer, int month, CancellationToken ct)
    {
        var rows = await seasons
            .Select(s => new
            {
                s.Id, s.Name, s.Kind, s.ProvinceId, ProvinceName = s.Province!.Name, s.StartMonth, s.EndMonth, s.CoverImageUrl,
                PlaceCount = s.Places.Count,
                Following = viewer != null && db.SeasonSubscriptions.Any(f => f.SeasonId == s.Id && f.UserId == viewer),
            })
            .ToListAsync(ct);
        var ids = rows.Select(r => r.Id).ToList();
        var today = VietnamTime.Today(clock);
        var since = today.AddDays(-SeasonReport.RecentDays);
        var reports = (await db.SeasonReports.AsNoTracking()
                .Where(r => ids.Contains(r.SeasonId) && !r.IsHidden && r.ObservedOn > since)
                .Select(r => new { r.SeasonId, r.Status, r.ObservedOn }).ToListAsync(ct))
            .ToLookup(r => r.SeasonId, r => (r.Status, r.ObservedOn));
        return rows.Select(r => new SeasonSummaryDto(r.Id, r.Name, r.Kind, r.ProvinceId, r.ProvinceName, r.StartMonth, r.EndMonth,
                SeasonCalendar.Covers(r.StartMonth, r.EndMonth, month), SeasonCalendar.MonthsUntilStart(r.StartMonth, month), r.CoverImageUrl,
                r.PlaceCount, r.Following, SeasonCalendar.CurrentStatus(reports[r.Id], today)))
            .ToList();
    }

    public async Task<IReadOnlyList<SeasonSummaryDto>> CalendarAsync(Guid? viewer, SeasonQuery query, CancellationToken ct)
    {
        var month = query.Month is { } m && SeasonCalendar.IsValidMonth(m) ? m : ThisMonth;
        var seasons = Active;
        if (query.ProvinceId is { } p) seasons = seasons.Where(s => s.ProvinceId == p);
        if (query.Kind is { } k) seasons = seasons.Where(s => s.Kind == k);
        if (query.Following && viewer is { } me) seasons = seasons.Where(s => db.SeasonSubscriptions.Any(f => f.SeasonId == s.Id && f.UserId == me));
        var all = await SummariesAsync(seasons, viewer, month, ct);
        // the month's seasons first (hazards last among them), then the coming ones; "following" shows them all
        return all.Where(s => query.Following || s.InSeason || s.MonthsUntilStart <= 2)
            .OrderByDescending(s => s.InSeason)
            .ThenBy(s => s.Kind == SeasonKind.Hazard)
            .ThenBy(s => s.MonthsUntilStart)
            .ThenBy(s => s.ProvinceName)
            .ThenBy(s => s.Name)
            .ToList();
    }

    public async Task<SeasonDetailDto> GetAsync(Guid? viewer, Guid id, CancellationToken ct)
    {
        var summary = (await SummariesAsync(Active.Where(s => s.Id == id), viewer, ThisMonth, ct)).FirstOrDefault()
                      ?? throw AppException.NotFound(Messages.SeasonNotFound);
        var season = await db.Seasons.AsNoTracking().FirstAsync(s => s.Id == id, ct);
        var places = await (from sp in db.SeasonPlaces.AsNoTracking()
                            join p in db.Places.AsNoTracking() on sp.PlaceId equals p.Id
                            where sp.SeasonId == id && p.Status == PlaceStatus.Approved
                            orderby p.RatingCount descending, p.Name
                            select new SeasonPlaceDto(p.Id, p.Name, p.Category.Name, p.CoverImageUrl,
                                p.Location.Y, p.Location.X)).ToListAsync(ct);
        var reportRows = await db.SeasonReports.AsNoTracking().Where(r => r.SeasonId == id && !r.IsHidden)
            .OrderByDescending(r => r.ObservedOn).ThenByDescending(r => r.CreatedAt).Take(20).ToListAsync(ct);
        var users = await PostQueries.UsersAsync(db, reportRows.Select(r => r.UserId), ct);
        var today = VietnamTime.Today(clock);
        // Count every report of the last 14 days, not only the 20 listed.
        var recentFrom = today.AddDays(-SeasonReport.RecentDays);
        var counts = (await db.SeasonReports.AsNoTracking().Where(r => r.SeasonId == id && !r.IsHidden && r.ObservedOn > recentFrom)
                .GroupBy(r => r.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct))
            .ToDictionary(g => g.Key, g => g.Count);
        var followers = await db.SeasonSubscriptions.CountAsync(f => f.SeasonId == id, ct);
        return new SeasonDetailDto(summary, season.Description, season.Tips, season.SourceUrl, season.SourceNote, season.VerifiedAt, places,
            reportRows.Where(r => users.ContainsKey(r.UserId)).Select(r => ToDto(r, users[r.UserId], viewer)).ToList(), counts, followers);
    }

    public async Task<IReadOnlyList<SeasonSummaryDto>> OfPlaceAsync(Guid? viewer, Guid placeId, CancellationToken ct)
    {
        var provinceId = await db.Places.Where(p => p.Id == placeId).Select(p => p.ProvinceId).FirstOrDefaultAsync(ct); // int?, null when unknown
        var month = ThisMonth;
        var linked = await SummariesAsync(Active.Where(s => s.Places.Any(p => p.PlaceId == placeId)), viewer, month, ct);
        var hazards = provinceId is { } pid
            ? (await SummariesAsync(Active.Where(s => s.Kind == SeasonKind.Hazard && s.ProvinceId == pid), viewer, month, ct)).Where(s => s.InSeason)
            : [];
        return hazards.Concat(linked.Where(l => l.Kind != SeasonKind.Hazard)).DistinctBy(s => s.Id).ToList();
    }

    public async Task<IReadOnlyList<SeasonSummaryDto>> HazardsAsync(IReadOnlyCollection<int> provinceIds, IReadOnlyCollection<int> months,
        CancellationToken ct)
    {
        if (provinceIds.Count == 0 || months.Count == 0) return [];
        var hazards = await SummariesAsync(Active.Where(s => s.Kind == SeasonKind.Hazard && provinceIds.Contains(s.ProvinceId)), null, ThisMonth, ct);
        return hazards.Where(h => months.Any(m => SeasonCalendar.Covers(h.StartMonth, h.EndMonth, m))).ToList();
    }

    public async Task<IReadOnlyList<SeasonMapPointDto>> MapAsync(int? month, CancellationToken ct)
    {
        var m = month is { } x && SeasonCalendar.IsValidMonth(x) ? x : ThisMonth;
        var rows = await (from s in Active
                          where s.Kind != SeasonKind.Hazard
                          from sp in s.Places
                          join p in db.Places.AsNoTracking() on sp.PlaceId equals p.Id
                          where p.Status == PlaceStatus.Approved
                          select new { s.Id, s.Name, s.Kind, s.StartMonth, s.EndMonth, PlaceId = p.Id, PlaceName = p.Name, Lat = p.Location.Y, Lng = p.Location.X })
            .ToListAsync(ct);
        return rows.Where(r => SeasonCalendar.Covers(r.StartMonth, r.EndMonth, m))
            .Select(r => new SeasonMapPointDto(r.Id, r.Name, r.Kind, r.PlaceId, r.PlaceName, r.Lat, r.Lng)).ToList();
    }

    public async Task<IReadOnlyList<InSeasonProvinceDto>> InSeasonProvincesAsync(int? limit, CancellationToken ct)
    {
        var rows = await Active
            .Select(s => new InSeasonCandidate(s.Id, s.Name, s.Kind, s.ProvinceId, s.Province!.Name, s.StartMonth, s.EndMonth, s.VerifiedAt,
                s.Places.Count, s.CoverImageUrl))
            .ToListAsync(ct);
        return InSeasonProvinces.Pick(rows, ThisMonth, limit ?? InSeasonProvinces.DefaultLimit);
    }

    public async Task<SeasonReportDto> ReportAsync(Guid userId, Guid seasonId, CreateSeasonReportRequest request, CancellationToken ct)
    {
        var season = await Active.FirstOrDefaultAsync(s => s.Id == seasonId, ct) ?? throw AppException.NotFound(Messages.SeasonNotFound);
        if (season.Kind == SeasonKind.Hazard) throw AppException.BadRequest("season_hazard", Messages.SeasonHazardNoReport);
        var today = VietnamTime.Today(clock);
        var observed = request.ObservedOn ?? today;
        if (observed > today || observed <= today.AddDays(-SeasonReport.RecentDays))
            throw AppException.Validation(new Dictionary<string, string[]> { ["observedOn"] = [Messages.SeasonReportDate(SeasonReport.RecentDays)] });
        if (request.ImageUrl is { } url && !media.IsOwnUrl(url))
            throw AppException.Validation(new Dictionary<string, string[]> { ["imageUrl"] = [Messages.PostImageInvalid] });
        if (await db.SeasonReports.AnyAsync(r => r.SeasonId == seasonId && r.UserId == userId && r.ObservedOn == observed, ct))
            throw AppException.BadRequest("season_report_exists", Messages.SeasonReportOncePerDay);

        var report = new SeasonReport
        {
            SeasonId = seasonId, UserId = userId, Status = request.Status, Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
            ImageUrl = request.ImageUrl, ObservedOn = observed,
        };
        // the first "peak" report of the week is pushed to the followers (MU05)
        var firstPeak = request.Status == SeasonStatus.Peak
                        && !await db.SeasonReports.AnyAsync(r => r.SeasonId == seasonId && r.Status == SeasonStatus.Peak && !r.IsHidden
                                                                 && r.ObservedOn > today.AddDays(-7), ct);
        db.SeasonReports.Add(report);
        await db.SaveChangesAsync(ct);
        if (firstPeak)
        {
            var followers = await (from f in db.SeasonSubscriptions
                                   join u in db.Users on f.UserId equals u.Id
                                   where f.SeasonId == seasonId && f.UserId != userId && !u.IsDeleted
                                   select f.UserId).ToListAsync(ct);
            foreach (var f in followers)
                await notifications.NotifyAsync(new NotifyCommand(f, NotificationType.SeasonPeak, Messages.NotifySeasonPeak(season.Name), userId,
                    TargetId: seasonId), ct);
        }
        var user = (await PostQueries.UsersAsync(db, [userId], ct))[userId];
        return ToDto(report, user, userId);
    }

    public async Task DeleteReportAsync(Guid userId, Guid reportId, CancellationToken ct)
    {
        var report = await db.SeasonReports.FirstOrDefaultAsync(r => r.Id == reportId, ct) ?? throw AppException.NotFound(Messages.SeasonNotFound);
        if (report.UserId != userId) throw AppException.Forbidden("not_owner", Messages.NotYourContent);
        db.SeasonReports.Remove(report);
        await db.SaveChangesAsync(ct);
    }

    public async Task<SeasonSummaryDto> FollowAsync(Guid userId, Guid seasonId, bool follow, CancellationToken ct)
    {
        var kind = await Active.Where(s => s.Id == seasonId).Select(s => (SeasonKind?)s.Kind).FirstOrDefaultAsync(ct)
                   ?? throw AppException.NotFound(Messages.SeasonNotFound);
        // MU06: a hazard season is a warning only; it cannot be followed (unfollowing an old subscription is still allowed).
        if (follow && kind == SeasonKind.Hazard) throw AppException.BadRequest("season_hazard", Messages.SeasonHazardNoFollow);
        var existing = await db.SeasonSubscriptions.FirstOrDefaultAsync(f => f.SeasonId == seasonId && f.UserId == userId, ct);
        if (follow && existing is null)
        {
            // following during the season: no "it has started" message this year
            var season = await Active.FirstAsync(s => s.Id == seasonId, ct);
            db.SeasonSubscriptions.Add(new SeasonSubscription
            {
                UserId = userId, SeasonId = seasonId, LastStartNotifiedYear = season.Covers(ThisMonth) ? VietnamTime.Today(clock).Year : null,
            });
        }
        else if (!follow && existing is not null)
        {
            db.SeasonSubscriptions.Remove(existing);
        }
        await db.SaveChangesAsync(ct);
        return (await SummariesAsync(Active.Where(s => s.Id == seasonId), userId, ThisMonth, ct)).Single();
    }

    public async Task<int> NotifySeasonStartsAsync(CancellationToken ct)
    {
        var today = VietnamTime.Today(clock);
        var started = (await Active.Where(s => s.Kind != SeasonKind.Hazard && s.StartMonth == today.Month).Select(s => new { s.Id, s.Name }).ToListAsync(ct))
            .ToDictionary(s => s.Id, s => s.Name);
        if (started.Count == 0) return 0;
        var ids = started.Keys.ToList();
        var due = await (from f in db.SeasonSubscriptions
                         join u in db.Users on f.UserId equals u.Id
                         where ids.Contains(f.SeasonId) && !u.IsDeleted && (f.LastStartNotifiedYear == null || f.LastStartNotifiedYear < today.Year)
                         select f).ToListAsync(ct);
        foreach (var f in due)
        {
            f.LastStartNotifiedYear = today.Year;
            await notifications.NotifyAsync(new NotifyCommand(f.UserId, NotificationType.SeasonStarted, Messages.NotifySeasonStarted(started[f.SeasonId]),
                TargetId: f.SeasonId), ct);
        }
        await db.SaveChangesAsync(ct);
        return due.Count;
    }

    private static SeasonReportDto ToDto(SeasonReport r, UserSummaryDto user, Guid? viewer) =>
        new(r.Id, user, r.Status, r.Note, r.ImageUrl, r.ObservedOn, r.CreatedAt, r.UserId == viewer);
}

internal sealed class CreateSeasonReportRequestValidator : AbstractValidator<CreateSeasonReportRequest>
{
    public CreateSeasonReportRequestValidator()
    {
        RuleFor(x => x.Status).IsInEnum();
        RuleFor(x => x.Note).MaximumLength(SeasonReport.NoteMaxLength);
        RuleFor(x => x.ImageUrl).MaximumLength(500);
    }
}
