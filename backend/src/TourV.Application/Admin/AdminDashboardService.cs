using Microsoft.EntityFrameworkCore;
using TourV.Application.Abstractions;
using TourV.Domain.Common;
using TourV.Domain.Places;
using TourV.Domain.Prices;
using TourV.Domain.Safety;
using TourV.Domain.Social;

namespace TourV.Application.Admin;

public sealed record DailyPoint(DateOnly Date, int NewUsers, int Posts, int CheckIns);
public sealed record RankRow(string Name, string? Detail, int Count);

/// <summary>SOS figures only (count, status, reaction time). The admin never sees SOS positions.</summary>
public sealed record SosSummary(int Total, int Open, int Resolved, int Expired, int Cancelled, int SentOffline, int Acknowledged,
    double? AverageAckMinutes);

/// <summary>AI02 quality figures for the evaluation chapter (response time, JSON validity).</summary>
public sealed record AiSummary(int Requests, int Succeeded, double? SuccessRate, double? JsonValidFirstTryRate, double? AverageLatencyMs,
    double? P95LatencyMs, int ItemsRemoved);

public sealed record QueueCounts(int Reports, int Prices, int Places, int HotlineReports, int HotlinesToReview, int PlaceInfoReports = 0);

public sealed record DashboardDto(
    int Days,
    int Users,
    int NewUsers,
    int Posts,
    int NewPosts,
    int CheckIns,
    int NewCheckIns,
    int Reviews,
    int Places,
    int PriceReports,
    IReadOnlyList<DailyPoint> Daily,
    IReadOnlyList<RankRow> TopPlaces,
    IReadOnlyList<RankRow> TopProvinces,
    IReadOnlyList<RankRow> PlacesByCategory,
    SosSummary Sos,
    AiSummary Ai,
    QueueCounts Queues);

public interface IAdminDashboardService
{
    Task<DashboardDto> GetAsync(int days, CancellationToken ct);
}

/// <summary>QT01: dashboard of the admin site. Aggregates only, no personal data and no SOS location.</summary>
public sealed class AdminDashboardService(IAppDbContext db, TimeProvider clock) : IAdminDashboardService
{
    public static readonly int[] AllowedDays = [7, 30, 90];

    public async Task<DashboardDto> GetAsync(int days, CancellationToken ct)
    {
        days = AllowedDays.Contains(days) ? days : 30;
        var now = clock.GetUtcNow().UtcDateTime;
        var firstDay = VietnamTime.Today(clock).AddDays(-(days - 1));
        var since = firstDay.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc) - VietnamTime.Offset; // local midnight in UTC

        // Daily series: timestamps of the period grouped by local day (a few thousand rows at most).
        var userTimes = await db.Users.AsNoTracking().Where(u => !u.IsDeleted && u.CreatedAt >= since).Select(u => u.CreatedAt).ToListAsync(ct);
        var postTimes = await db.Posts.AsNoTracking().Where(p => p.CreatedAt >= since).Select(p => p.CreatedAt).ToListAsync(ct);
        var checkInTimes = await db.CheckIns.AsNoTracking().Where(c => c.CheckedInAt >= since).Select(c => c.CheckedInAt).ToListAsync(ct);
        var daily = BuildDaily(firstDay, days, userTimes, postTimes, checkInTimes);

        var topPlaceRows = await db.CheckIns.AsNoTracking().Where(c => c.CheckedInAt >= since)
            .GroupBy(c => c.PlaceId).Select(g => new { PlaceId = g.Key, Count = g.Count() })
            .OrderByDescending(x => x.Count).Take(10).ToListAsync(ct);
        var placeIds = topPlaceRows.Select(x => x.PlaceId).ToList();
        var placeNames = await db.Places.AsNoTracking().IgnoreQueryFilters().Where(p => placeIds.Contains(p.Id))
            .Select(p => new { p.Id, p.Name, Province = db.Provinces.Where(v => v.Id == p.ProvinceId).Select(v => v.Name).FirstOrDefault() })
            .ToDictionaryAsync(p => p.Id, ct);
        var topPlaces = topPlaceRows.Where(r => placeNames.ContainsKey(r.PlaceId))
            .Select(r => new RankRow(placeNames[r.PlaceId].Name, placeNames[r.PlaceId].Province, r.Count)).ToList();

        var provinceRows = await (from c in db.CheckIns.AsNoTracking()
                                  join p in db.Places.IgnoreQueryFilters() on c.PlaceId equals p.Id
                                  where c.CheckedInAt >= since && p.ProvinceId != null
                                  group c by p.ProvinceId into g
                                  select new { ProvinceId = g.Key, Count = g.Count() })
            .OrderByDescending(x => x.Count).Take(10).ToListAsync(ct);
        var provinceNames = await db.Provinces.AsNoTracking().ToDictionaryAsync(p => p.Id, p => p.Name, ct);
        var topProvinces = provinceRows.Select(r => new RankRow(provinceNames.GetValueOrDefault(r.ProvinceId!.Value, "?"), null, r.Count)).ToList();

        var byCategory = await db.Places.AsNoTracking().Where(p => p.Status == PlaceStatus.Approved && !p.Category.IsEmergency)
            .GroupBy(p => p.Category.Name).Select(g => new { Name = g.Key, Count = g.Count() })
            .OrderByDescending(x => x.Count).ToListAsync(ct);

        return new DashboardDto(
            days,
            Users: await db.Users.CountAsync(u => !u.IsDeleted, ct),
            NewUsers: userTimes.Count,
            Posts: await db.Posts.CountAsync(ct),
            NewPosts: postTimes.Count,
            CheckIns: await db.CheckIns.CountAsync(ct),
            NewCheckIns: checkInTimes.Count,
            Reviews: await db.Reviews.CountAsync(ct),
            Places: await db.Places.CountAsync(p => p.Status == PlaceStatus.Approved && !p.Category.IsEmergency, ct),
            PriceReports: await db.PriceReports.CountAsync(r => r.Status == PriceReportStatus.Approved, ct),
            daily,
            topPlaces,
            topProvinces,
            byCategory.Select(c => new RankRow(c.Name, null, c.Count)).ToList(),
            await SosAsync(since, ct),
            await AiAsync(since, ct),
            await QueuesAsync(now, ct));
    }

    internal static IReadOnlyList<DailyPoint> BuildDaily(DateOnly firstDay, int days, IEnumerable<DateTime> users, IEnumerable<DateTime> posts,
        IEnumerable<DateTime> checkIns)
    {
        static Dictionary<DateOnly, int> ByDay(IEnumerable<DateTime> utc) =>
            utc.GroupBy(t => DateOnly.FromDateTime(VietnamTime.ToLocal(t))).ToDictionary(g => g.Key, g => g.Count());
        var u = ByDay(users);
        var p = ByDay(posts);
        var c = ByDay(checkIns);
        return Enumerable.Range(0, days).Select(i => firstDay.AddDays(i))
            .Select(d => new DailyPoint(d, u.GetValueOrDefault(d), p.GetValueOrDefault(d), c.GetValueOrDefault(d))).ToList();
    }

    private async Task<SosSummary> SosAsync(DateTime since, CancellationToken ct)
    {
        // Only status and times are read: SosLocations is never queried by the admin site.
        var events = await db.SosEvents.AsNoTracking().Where(e => e.StartedAt >= since)
            .Select(e => new { e.Status, e.StartedAt, e.AcknowledgedAt, e.CreatedOffline }).ToListAsync(ct);
        var ackMinutes = events.Where(e => e.AcknowledgedAt != null)
            .Select(e => (e.AcknowledgedAt!.Value - e.StartedAt).TotalMinutes).Where(m => m >= 0).ToList();
        return new SosSummary(
            events.Count,
            events.Count(e => e.Status is SosStatus.Active or SosStatus.Acknowledged),
            events.Count(e => e.Status == SosStatus.Resolved),
            events.Count(e => e.Status == SosStatus.Expired),
            events.Count(e => e.Status == SosStatus.Cancelled),
            events.Count(e => e.CreatedOffline),
            ackMinutes.Count,
            ackMinutes.Count == 0 ? null : Math.Round(ackMinutes.Average(), 1));
    }

    private async Task<AiSummary> AiAsync(DateTime since, CancellationToken ct)
    {
        var logs = await db.AiRequestLogs.AsNoTracking().Where(l => l.Kind == TourV.Domain.Ai.AiKinds.Itinerary && l.CreatedAt >= since)
            .Select(l => new { l.Success, l.JsonValidFirstTry, l.LatencyMs, l.ItemsRemoved }).ToListAsync(ct);
        if (logs.Count == 0) return new AiSummary(0, 0, null, null, null, null, 0);
        var latencies = logs.Select(l => (double)l.LatencyMs).Order().ToList();
        return new AiSummary(
            logs.Count,
            logs.Count(l => l.Success),
            Math.Round(100.0 * logs.Count(l => l.Success) / logs.Count, 1),
            Math.Round(100.0 * logs.Count(l => l.JsonValidFirstTry) / logs.Count, 1),
            Math.Round(latencies.Average()),
            Math.Round(Percentile(latencies, 0.95)),
            logs.Sum(l => l.ItemsRemoved));
    }

    private async Task<QueueCounts> QueuesAsync(DateTime now, CancellationToken ct)
    {
        var reviewBefore = now - Hotline.ReviewAfter;
        return new QueueCounts(
            await db.Reports.Where(r => r.Status == ReportStatus.Pending).Select(r => new { r.TargetType, r.TargetId }).Distinct().CountAsync(ct),
            await db.PriceReports.CountAsync(r => r.Status == PriceReportStatus.Pending, ct),
            await db.Places.CountAsync(p => p.Status == PlaceStatus.Pending, ct),
            await db.HotlineReports.CountAsync(r => r.Status == HotlineReportStatus.Pending, ct),
            await db.Hotlines.CountAsync(h => h.IsActive && (h.VerifiedAt == null || h.VerifiedAt < reviewBefore), ct),
            await db.PlaceInfoReports.CountAsync(r => r.Status == PlaceInfoReportStatus.Pending, ct));
    }

    /// <summary>Nearest-rank percentile of a sorted list.</summary>
    internal static double Percentile(IReadOnlyList<double> sorted, double p)
    {
        if (sorted.Count == 0) return 0;
        var rank = (int)Math.Ceiling(p * sorted.Count) - 1;
        return sorted[Math.Clamp(rank, 0, sorted.Count - 1)];
    }
}
