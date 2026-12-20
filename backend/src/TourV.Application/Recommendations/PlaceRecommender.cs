namespace TourV.Application.Recommendations;

/// <summary>AI01 weights (config section "Recommendation:Weights"). They are normalised to sum 1.</summary>
public sealed class RecommendationWeights
{
    public const string Section = "Recommendation:Weights";
    public double Interest { get; set; } = 0.35;   // S1
    public double Distance { get; set; } = 0.25;   // S2
    public double Quality { get; set; } = 0.20;    // S3
    public double Popularity { get; set; } = 0.10; // S4
    public double Social { get; set; } = 0.10;     // S5
    /// <summary>
    /// S6 "đang vào mùa" (P2 seasons). With the defaults the weights sum to 1.10 and are normalised, so S1..S5 keep
    /// their relative weights (0.318, 0.227, 0.182, 0.091, 0.091) and S6 counts 0.091.
    /// </summary>
    public double Season { get; set; } = 0.10;     // S6
}

/// <summary>Everything the formula needs about one candidate place.</summary>
public sealed record CandidateFeatures(
    Guid PlaceId,
    IReadOnlyCollection<int> TagIds,
    int CategoryId,
    /// <summary>Null when the user did not share a position (S2 is then neutral).</summary>
    double? DistanceKm,
    double BayesianRating,
    int CheckIns,
    int Saves,
    int Posts,
    /// <summary>How many people the user follows checked in here or rated it ≥ 4.</summary>
    int FolloweesWhoLiked,
    /// <summary>S6: the place belongs to an active (non-hazard) season covering this month.</summary>
    bool InSeason = false);

/// <summary>User side of S1 and S5.</summary>
public sealed record UserTaste(IReadOnlyCollection<int> InterestTagIds, IReadOnlyCollection<int> FavouriteCategoryIds, int FolloweeCount);

public sealed record ScoreComponents(double S1Interest, double S2Distance, double S3Quality, double S4Popularity, double S5Social,
    double S6Season = 0);

public sealed record ScoredCandidate(Guid PlaceId, double Score, ScoreComponents Components, ScoreComponents Contributions);

/// <summary>
/// AI01 formula, every component in [0, 1]:
/// S1 = Jaccard(place tags + category, user interests + favourite categories),
/// S2 = 1 / (1 + d_km / 10), S3 = Bayesian rating / 5, S4 = log(1 + checkins + saves + posts) / max over candidates,
/// S5 = share of followed people who checked in or rated ≥ 4, S6 = 1 when the place is in season this month (P2).
/// Score = 0.35·S1 + 0.25·S2 + 0.20·S3 + 0.10·S4 + 0.10·S5 + 0.10·S6, weights normalised to sum 1.
/// </summary>
public static class PlaceRecommender
{
    public const double NeutralDistanceScore = 0.5;

    public static IReadOnlyList<ScoredCandidate> Rank(IReadOnlyCollection<CandidateFeatures> candidates, UserTaste taste,
        RecommendationWeights weights, int top)
    {
        if (candidates.Count == 0) return [];
        var w = Normalise(weights);
        var userSet = taste.InterestTagIds.Select(Tag).Concat(taste.FavouriteCategoryIds.Select(Category)).ToHashSet();
        var maxPopularity = candidates.Max(c => Math.Log(1 + c.CheckIns + c.Saves + c.Posts));

        return candidates
            .Select(c =>
            {
                var placeSet = c.TagIds.Select(Tag).Append(Category(c.CategoryId)).ToHashSet();
                var s1 = Jaccard(placeSet, userSet);
                var s2 = c.DistanceKm is { } d ? DistanceScore(d) : NeutralDistanceScore;
                var s3 = Math.Clamp(c.BayesianRating / 5.0, 0, 1);
                var s4 = maxPopularity <= 0 ? 0 : Math.Log(1 + c.CheckIns + c.Saves + c.Posts) / maxPopularity;
                var s5 = taste.FolloweeCount == 0 ? 0 : Math.Clamp((double)c.FolloweesWhoLiked / taste.FolloweeCount, 0, 1);
                var s6 = c.InSeason ? 1.0 : 0.0;
                var parts = new ScoreComponents(w.Interest * s1, w.Distance * s2, w.Quality * s3,
                    w.Popularity * s4, w.Social * s5, w.Season * s6);
                var score = parts.S1Interest + parts.S2Distance + parts.S3Quality + parts.S4Popularity + parts.S5Social + parts.S6Season;
                return new ScoredCandidate(c.PlaceId, Math.Round(score, 4),
                    new ScoreComponents(Math.Round(s1, 4), Math.Round(s2, 4), Math.Round(s3, 4), Math.Round(s4, 4), Math.Round(s5, 4), s6), parts);
            })
            .OrderByDescending(s => s.Score)
            .ThenBy(s => s.PlaceId)
            .Take(top)
            .ToList();
    }

    public static double DistanceScore(double km) => 1 / (1 + Math.Max(0, km) / 10);

    public static double Jaccard<T>(IReadOnlySet<T> a, IReadOnlySet<T> b)
    {
        if (a.Count == 0 && b.Count == 0) return 0;
        var intersection = a.Count(b.Contains);
        var union = a.Count + b.Count - intersection;
        return union == 0 ? 0 : (double)intersection / union;
    }

    /// <summary>Categories the user checks in at or saves at least twice (at most 3) are part of the taste.</summary>
    public static IReadOnlyList<int> FavouriteCategories(IEnumerable<int> categoryOfEachCheckInOrSave) =>
        categoryOfEachCheckInOrSave.GroupBy(c => c).Where(g => g.Count() >= 2)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key).Take(3).Select(g => g.Key).ToList();

    private static RecommendationWeights Normalise(RecommendationWeights w)
    {
        var sum = w.Interest + w.Distance + w.Quality + w.Popularity + w.Social + w.Season;
        if (sum <= 0) return Normalise(new RecommendationWeights());
        return new RecommendationWeights
        {
            Interest = w.Interest / sum, Distance = w.Distance / sum, Quality = w.Quality / sum,
            Popularity = w.Popularity / sum, Social = w.Social / sum, Season = w.Season / sum,
        };
    }

    private static string Tag(int id) => $"t:{id}";
    private static string Category(int id) => $"c:{id}";
}
