using NetTopologySuite.Geometries;
using TourV.Domain.Common;

namespace TourV.Domain.Prices;

public enum PriceItemType : byte { Ticket = 0, Food = 1, Drink = 2, Parking = 3, Room = 4, Transport = 5, Rental = 6, Other = 7 }

public enum PriceReportStatus : byte { Pending = 0, Approved = 1, Rejected = 2 }

/// <summary>PR: a price paid at a place, reported by a user (proof: GPS ≤ 300 m or a receipt photo).</summary>
public class PriceReport : Entity
{
    public const int ItemNameMaxLength = 100;

    public Guid PlaceId { get; set; }
    public Guid UserId { get; set; }
    public PriceItemType ItemType { get; set; }
    public string ItemName { get; set; } = string.Empty;
    /// <summary>VND.</summary>
    public long Price { get; set; }
    public DateOnly PaidAt { get; set; }
    public string? ReceiptImageUrl { get; set; }
    /// <summary>Position when reporting (only when the user chose to prove it with GPS).</summary>
    public Point? Location { get; set; }
    public double? DistanceMeters { get; set; }
    public PriceReportStatus Status { get; set; }
    /// <summary>Why the report went to the moderation queue (QT03).</summary>
    public string? FlagReason { get; set; }
    public string? ModerationNote { get; set; }
    public DateTime? ModeratedAt { get; set; }
    /// <summary>
    /// The amount the app read from the receipt photo on the phone (OCR, before the user corrected it). Kept only to
    /// measure how often OCR reads the right amount (OcrPrice == Price); the receipt image never leaves Cloudinary.
    /// </summary>
    public long? OcrPrice { get; set; }
}

/// <summary>Business rules of the community price board.</summary>
public static class PriceRules
{
    public const double MaxDistanceMeters = 300;
    public const int MinReportsForStats = 5;
    public const int WindowMonths = 6;
    public const double UnusualFactor = 1.5;
    public const double ModerationFactor = 3.0;
    public const long MaxPrice = 1_000_000_000;

    /// <summary>A report needs a position at most 300 m from the place or a receipt photo.</summary>
    public static bool HasProof(double? distanceMeters, bool hasReceipt) =>
        hasReceipt || distanceMeters is <= MaxDistanceMeters;

    /// <summary>Above 1.5 × median: "Giá cao bất thường" warning with the tourism hotline of the province.</summary>
    public static bool IsUnusual(long price, double? median) => median is > 0 && price > UnusualFactor * median.Value;

    /// <summary>
    /// Deviating more than 3 × from the median (above 3 × median or below median / 3) sends the report to moderation.
    /// </summary>
    public static bool NeedsModeration(long price, double? median) =>
        median is > 0 && (price > ModerationFactor * median.Value || price < median.Value / ModerationFactor);

    public static DateOnly WindowStart(DateOnly today) => today.AddMonths(-WindowMonths);
}

public sealed record PriceSummary(int Count, double Median, double P10, double P90);

/// <summary>Where an area estimate comes from: same-category places within 2 km, or in the same province.</summary>
public enum PriceEstimateScope : byte { Nearby = 0, Province = 1 }

/// <summary>One approved report (last 6 months) of the same item type at a place of the same category.</summary>
public sealed record AreaPriceSample(Guid PlaceId, double DistanceKm, bool SameProvince, long Price);

public sealed record PriceEstimate(PriceEstimateScope Scope, PriceSummary Summary, int PlaceCount);

/// <summary>
/// PR, area estimate (decided 2026-12-06): when a place has fewer than 5 approved reports for an item type, the app shows the
/// median of the same item type at places of the same category, first within 2 km, else in the same province. The pool
/// must hold ≥ 5 reports from ≥ 2 places, so one neighbour never sets the "area" price. Always labelled as an estimate.
/// </summary>
public static class PriceEstimator
{
    public const double NearbyRadiusKm = 2;
    public const int MinPlaces = 2;

    public static PriceEstimate? Estimate(IReadOnlyCollection<AreaPriceSample> samples)
    {
        var nearby = samples.Where(s => s.DistanceKm <= NearbyRadiusKm).ToList();
        if (TryPool(nearby, PriceEstimateScope.Nearby) is { } near) return near;
        return TryPool(samples.Where(s => s.SameProvince).ToList(), PriceEstimateScope.Province);
    }

    private static PriceEstimate? TryPool(IReadOnlyCollection<AreaPriceSample> pool, PriceEstimateScope scope)
    {
        var places = pool.Select(s => s.PlaceId).Distinct().Count();
        if (places < MinPlaces) return null;
        return PriceStatistics.Compute(pool.Select(s => s.Price).ToList()) is { } summary ? new PriceEstimate(scope, summary, places) : null;
    }
}

/// <summary>One approved report (last 6 months) with the median it is compared with.</summary>
public sealed record HotspotSample(Guid PlaceId, PriceItemType ItemType, long Price, double ReferenceMedian);

public sealed record PriceHotspot(Guid PlaceId, int Reports, int Unusual, double Rate, IReadOnlyList<PriceItemType> ItemTypes);

/// <summary>
/// PR, overpricing hotspots (decided 2026-12-06): a place is a hotspot when, among its approved reports of the last 6 months,
/// at least 2 and at least 20% are above 1.5 × the reference median (the same "Giá cao bất thường" rule). Reference median:
/// the place's own median for that item type (≥ 5 reports), else the area estimate. Pending/rejected reports never count.
/// </summary>
public static class PriceHotspots
{
    public const int MinUnusual = 2;
    public const double MinRate = 0.2;

    public static IReadOnlyList<PriceHotspot> Find(IEnumerable<HotspotSample> samples) =>
        samples.GroupBy(s => s.PlaceId)
            .Select(g =>
            {
                var unusual = g.Where(s => PriceRules.IsUnusual(s.Price, s.ReferenceMedian)).ToList();
                var count = g.Count();
                return new PriceHotspot(g.Key, count, unusual.Count, count == 0 ? 0 : (double)unusual.Count / count,
                    unusual.Select(s => s.ItemType).Distinct().Order().ToList());
            })
            .Where(h => h.Unusual >= MinUnusual && h.Rate >= MinRate)
            .OrderByDescending(h => h.Unusual).ThenByDescending(h => h.Rate).ThenBy(h => h.PlaceId)
            .ToList();
}

/// <summary>Median and P10-P90 (no mean: a few extreme prices must not move the figure).</summary>
public static class PriceStatistics
{
    /// <summary>Null when there are fewer than 5 prices.</summary>
    public static PriceSummary? Compute(IReadOnlyCollection<long> prices)
    {
        if (prices.Count < PriceRules.MinReportsForStats) return null;
        var sorted = prices.Order().Select(p => (double)p).ToArray();
        return new PriceSummary(sorted.Length, Percentile(sorted, 0.5), Percentile(sorted, 0.1), Percentile(sorted, 0.9));
    }

    /// <summary>Linear interpolation between closest ranks (same as Excel PERCENTILE.INC).</summary>
    public static double Percentile(IReadOnlyList<double> sorted, double p)
    {
        if (sorted.Count == 0) throw new ArgumentException("Empty list", nameof(sorted));
        var rank = p * (sorted.Count - 1);
        var lower = (int)Math.Floor(rank);
        var upper = (int)Math.Ceiling(rank);
        return sorted[lower] + (sorted[upper] - sorted[lower]) * (rank - lower);
    }
}
