using Microsoft.EntityFrameworkCore;
using TourV.Application.Abstractions;
using TourV.Domain.Common;
using TourV.Domain.Places;
using TourV.Domain.Prices;

namespace TourV.Application.Places;

/// <summary>A place that needs an area estimate.</summary>
public sealed record AreaPriceTarget(Guid PlaceId, int CategoryId, int? ProvinceId, double Lat, double Lng);

/// <summary>An approved report of the last 6 months with the place it belongs to.</summary>
public sealed record AreaPriceRow(Guid PlaceId, PriceItemType ItemType, long Price, int CategoryId, int? ProvinceId, double Lat, double Lng);

/// <summary>
/// Loads the approved reports (last 6 months) of same-category places in the provinces of the targets or within 2 km of
/// them, in one query, then applies <see cref="PriceEstimator"/> per target and item type.
/// </summary>
public static class AreaPrices
{
    public static async Task<Dictionary<(Guid PlaceId, PriceItemType ItemType), PriceEstimate>> EstimateAsync(IAppDbContext db,
        IReadOnlyCollection<AreaPriceTarget> targets, PriceItemType? itemType, DateOnly today, CancellationToken ct)
    {
        if (targets.Count == 0) return [];
        var categoryIds = targets.Select(t => t.CategoryId).Distinct().ToList();
        var provinceIds = targets.Where(t => t.ProvinceId is not null).Select(t => t.ProvinceId!.Value).Distinct().ToList();
        // One circle that holds every target plus the 2 km neighbourhood (places near a province border, or without a province).
        var centreLat = targets.Average(t => t.Lat);
        var centreLng = targets.Average(t => t.Lng);
        var radiusM = targets.Max(t => Geo.HaversineMeters(centreLat, centreLng, t.Lat, t.Lng)) + PriceEstimator.NearbyRadiusKm * 1000;
        var centre = Geo.Point(centreLat, centreLng);

        var query = Approved(db, today).Where(x => categoryIds.Contains(x.CategoryId)
            && ((x.ProvinceId != null && provinceIds.Contains(x.ProvinceId.Value)) || x.Location.IsWithinDistance(centre, radiusM)));
        if (itemType is { } type) query = query.Where(x => x.ItemType == type);
        var rows = await ToRowsAsync(query, ct);
        return Estimate(targets, rows);
    }

    /// <summary>Approved reports of the last 6 months at approved places, optionally of one province.</summary>
    public static Task<List<AreaPriceRow>> LoadAsync(IAppDbContext db, int? provinceId, DateOnly today, CancellationToken ct) =>
        ToRowsAsync(provinceId is null ? Approved(db, today) : Approved(db, today).Where(x => x.ProvinceId == provinceId), ct);

    /// <summary>Pure part: estimates of each target from rows already loaded.</summary>
    public static Dictionary<(Guid PlaceId, PriceItemType ItemType), PriceEstimate> Estimate(IReadOnlyCollection<AreaPriceTarget> targets,
        IReadOnlyCollection<AreaPriceRow> rows)
    {
        var result = new Dictionary<(Guid, PriceItemType), PriceEstimate>();
        var byCategory = rows.ToLookup(r => r.CategoryId);
        foreach (var t in targets)
        {
            var samples = byCategory[t.CategoryId].Select(r => (r.ItemType, Sample: new AreaPriceSample(r.PlaceId,
                Geo.HaversineMeters(t.Lat, t.Lng, r.Lat, r.Lng) / 1000, t.ProvinceId is not null && r.ProvinceId == t.ProvinceId, r.Price)));
            foreach (var g in samples.GroupBy(s => s.ItemType))
                if (PriceEstimator.Estimate(g.Select(x => x.Sample).ToList()) is { } estimate)
                    result[(t.PlaceId, g.Key)] = estimate;
        }
        return result;
    }

    private sealed class Joined
    {
        public Guid PlaceId { get; init; }
        public PriceItemType ItemType { get; init; }
        public long Price { get; init; }
        public int CategoryId { get; init; }
        public int? ProvinceId { get; init; }
        public NetTopologySuite.Geometries.Point Location { get; init; } = null!;
    }

    private static IQueryable<Joined> Approved(IAppDbContext db, DateOnly today)
    {
        var since = PriceRules.WindowStart(today);
        return from r in db.PriceReports.AsNoTracking()
               join p in db.Places on r.PlaceId equals p.Id
               where r.Status == PriceReportStatus.Approved && r.PaidAt >= since && p.Status == PlaceStatus.Approved && !p.IsDeleted
               select new Joined { PlaceId = r.PlaceId, ItemType = r.ItemType, Price = r.Price, CategoryId = p.CategoryId, ProvinceId = p.ProvinceId, Location = p.Location };
    }

    private static async Task<List<AreaPriceRow>> ToRowsAsync(IQueryable<Joined> query, CancellationToken ct) =>
        (await query.Select(x => new { x.PlaceId, x.ItemType, x.Price, x.CategoryId, x.ProvinceId, Lat = x.Location.Y, Lng = x.Location.X })
            .ToListAsync(ct))
        .Select(x => new AreaPriceRow(x.PlaceId, x.ItemType, x.Price, x.CategoryId, x.ProvinceId, x.Lat, x.Lng)).ToList();
}
