namespace TourV.Domain.Social;

/// <summary>Badges (decided 2026-12-06): computed from contributions, never stored.</summary>
public enum BadgeKind : byte
{
    /// <summary>Provinces with at least one check-in.</summary>
    Explorer = 0,
    CheckIn = 1,
    /// <summary>Approved price reports (PR).</summary>
    PriceHunter = 2,
    Reviewer = 3,
    /// <summary>Approved place proposals (DD05).</summary>
    Mapper = 4,
    /// <summary>Public posts that are not hidden.</summary>
    Storyteller = 5,
}

/// <summary>What one user contributed (in one province and period for the leaderboard; Provinces is 0 there).</summary>
public sealed record ContributionCounts(int CheckIns, int Provinces, int ApprovedPrices, int Reviews, int ApprovedProposals, int PublicPosts)
{
    public static readonly ContributionCounts Zero = new(0, 0, 0, 0, 0, 0);
}

/// <summary>Level 0 = not earned yet; NextTarget null at the highest level.</summary>
public sealed record BadgeProgress(BadgeKind Kind, int Level, int MaxLevel, int Value, int? NextTarget);

public static class Badges
{
    /// <summary>Thresholds of levels 1, 2, 3 (Explorer has a 4th level: all 34 provinces).</summary>
    public static readonly IReadOnlyDictionary<BadgeKind, int[]> Thresholds = new Dictionary<BadgeKind, int[]>
    {
        [BadgeKind.Explorer] = [3, 10, 20, 34],
        [BadgeKind.CheckIn] = [10, 50, 100],
        [BadgeKind.PriceHunter] = [5, 20, 50],
        [BadgeKind.Reviewer] = [5, 20, 50],
        [BadgeKind.Mapper] = [1, 5, 10],
        [BadgeKind.Storyteller] = [5, 20, 50],
    };

    public static int ValueOf(BadgeKind kind, ContributionCounts c) => kind switch
    {
        BadgeKind.Explorer => c.Provinces,
        BadgeKind.CheckIn => c.CheckIns,
        BadgeKind.PriceHunter => c.ApprovedPrices,
        BadgeKind.Reviewer => c.Reviews,
        BadgeKind.Mapper => c.ApprovedProposals,
        BadgeKind.Storyteller => c.PublicPosts,
        _ => 0,
    };

    public static BadgeProgress Evaluate(BadgeKind kind, ContributionCounts c)
    {
        var steps = Thresholds[kind];
        var value = ValueOf(kind, c);
        var level = steps.Count(t => value >= t);
        return new BadgeProgress(kind, level, steps.Length, value, level < steps.Length ? steps[level] : null);
    }

    public static IReadOnlyList<BadgeProgress> EvaluateAll(ContributionCounts c) =>
        Enum.GetValues<BadgeKind>().Select(k => Evaluate(k, c)).ToList();
}

/// <summary>
/// Contribution points of the leaderboard: data that helps other travellers weighs more. An approved price report 5,
/// an approved place proposal 10, a review 3, a public post 2, a public check-in 1.
/// </summary>
public static class ContributionScore
{
    public const int CheckIn = 1, Price = 5, Review = 3, Proposal = 10, Post = 2;

    public static int Of(ContributionCounts c) =>
        c.CheckIns * CheckIn + c.ApprovedPrices * Price + c.Reviews * Review + c.ApprovedProposals * Proposal + c.PublicPosts * Post;
}

public sealed record LeaderboardRow(Guid UserId, int Rank, int Score, ContributionCounts Counts);

public static class Leaderboard
{
    /// <summary>
    /// Highest score first; ties ordered by approved price reports, then user id. Equal scores share a rank (1, 2, 2, 4).
    /// Users with 0 points are left out.
    /// </summary>
    public static IReadOnlyList<LeaderboardRow> Rank(IEnumerable<(Guid UserId, ContributionCounts Counts)> users)
    {
        var ordered = users.Select(u => (u.UserId, u.Counts, Score: ContributionScore.Of(u.Counts)))
            .Where(u => u.Score > 0)
            .OrderByDescending(u => u.Score).ThenByDescending(u => u.Counts.ApprovedPrices).ThenBy(u => u.UserId)
            .ToList();
        var rows = new List<LeaderboardRow>(ordered.Count);
        for (var i = 0; i < ordered.Count; i++)
        {
            var rank = i > 0 && ordered[i].Score == ordered[i - 1].Score ? rows[i - 1].Rank : i + 1;
            rows.Add(new LeaderboardRow(ordered[i].UserId, rank, ordered[i].Score, ordered[i].Counts));
        }
        return rows;
    }
}
