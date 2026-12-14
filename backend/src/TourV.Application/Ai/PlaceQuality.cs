using System.Linq.Expressions;
using TourV.Domain.Places;

namespace TourV.Application.Ai;

/// <summary>
/// How complete and trustworthy a place's data is, 0–100 (chốt 13/12/2026, retrieval of AI02 and CB01): an official photo,
/// a description, opening hours, community reviews and a clear name. Used to choose the candidates sent to the model, so a
/// well-known sight with a photo and a description is not crowded out by a busy restaurant, and vague OSM names ("Thanh",
/// "bình thường") without any data go last. Pure, unit tested.
/// </summary>
public static class PlaceQuality
{
    /// <summary>Weight of data quality against the AI01 personal rank when the two are blended (the rest is the rank).</summary>
    public const double QualityWeight = 0.75;

    public static double Score(PlaceCoverKind cover, bool hasDescription, bool hasHours, int ratingCount, double ratingAverage, bool clearName)
    {
        var score = cover switch { PlaceCoverKind.Official => 35.0, PlaceCoverKind.Post => 20.0, _ => 0.0 }
                    + (hasDescription ? 15 : 0)
                    + (hasHours ? 10 : 0)
                    + 25 * Math.Min(1, Math.Log(1 + Math.Max(0, ratingCount)) / Math.Log(21))
                    + (ratingCount > 0 ? 15 * Math.Clamp((ratingAverage - 1) / 4, 0, 1) : 0);
        return clearName ? score : score * 0.3;
    }

    /// <summary>
    /// Blend of data quality and the position in the AI01 ranking (rankIndex 0 = best; null when the place is not in it):
    /// <c>0.75 · quality/100 + 0.25 · (1 − rankIndex/rankCount)</c>.
    /// </summary>
    public static double Blend(double quality, int? rankIndex, int rankCount) =>
        QualityWeight * quality / 100 + (1 - QualityWeight) * (rankIndex is { } i && rankCount > 0 ? 1 - (double)i / rankCount : 0);

    /// <summary>Coarse version for ordering in SQL (no logarithm): the notable places of an area.</summary>
    public static readonly Expression<Func<Place, int>> Sql = p =>
        (p.CoverKind == PlaceCoverKind.Official ? 35 : p.CoverKind == PlaceCoverKind.Post ? 20 : 0)
        + (p.Description != null && p.Description != "" ? 15 : 0)
        + (p.OpeningHours != null ? 10 : 0)
        + (p.RatingCount >= 20 ? 25 : p.RatingCount >= 5 ? 18 : p.RatingCount >= 1 ? 10 : 0);
}

/// <summary>CB01: which candidates go to the model, by kind (pure, unit tested).</summary>
public static class ChatCandidateMix
{
    public const string Sights = "sight";
    private static readonly HashSet<string> SightCodes = ["sightseeing", "culture-history", "nature"];

    /// <summary>"sight" for sightseeing, culture–history and nature; otherwise the category code.</summary>
    public static string Group(string categoryCode) => SightCodes.Contains(categoryCode) ? Sights : categoryCode;

    /// <summary>
    /// A general question ("Đà Lạt có gì chơi?") gets mostly sights, then meals and cafés, interleaved so the first places
    /// of the list (the ones the model cites) are not all of one kind: 15 slots = 8 sights, 4 food, 3 café.
    /// </summary>
    private static readonly string[] GeneralSlots =
        [Sights, Sights, "food", Sights, "cafe", Sights, "food", Sights, Sights, "food", "cafe", Sights, Sights, "food", "cafe"];

    /// <summary>
    /// Orders the pool (already scored) into at most <paramref name="max"/> ids. With categories asked: only those, best first.
    /// Without: the general slots, a slot whose kind is used up takes the best place left of any kind (lodging never).
    /// </summary>
    public static IReadOnlyList<Guid> Compose(IReadOnlyList<(Guid Id, string CategoryCode, double Score)> pool, IReadOnlySet<string> categories, int max)
    {
        if (categories.Count > 0)
            return pool.Where(p => categories.Contains(p.CategoryCode)).OrderByDescending(p => p.Score).Select(p => p.Id).Distinct().Take(max).ToList();
        var left = pool.Where(p => p.CategoryCode != "lodging").OrderByDescending(p => p.Score).DistinctBy(p => p.Id).ToList();
        var result = new List<Guid>();
        foreach (var slot in GeneralSlots.Concat(Enumerable.Repeat("", Math.Max(0, max - GeneralSlots.Length))))
        {
            if (result.Count >= max || left.Count == 0) break;
            var pick = left.FirstOrDefault(p => Group(p.CategoryCode) == slot);
            if (pick.Id == Guid.Empty) pick = left[0];
            result.Add(pick.Id);
            left.Remove(pick);
        }
        return result;
    }
}
