namespace TourV.Domain.Social;

/// <summary>XH03: the six reactions to a post. A tap gives <see cref="Like"/>; holding the button picks another one.</summary>
public enum Reaction : byte
{
    Like = 0,
    Love = 1,
    Curious = 2,
    Surprised = 3,
    Angry = 4,
    Sad = 5,
}

public static class Reactions
{
    /// <summary>How many reaction icons a post shows next to its total.</summary>
    public const int ShownOnPost = 3;

    /// <summary>
    /// The reactions a post shows: the most given first, ties in the order of the enum (Like first),
    /// reactions nobody gave are left out.
    /// </summary>
    public static IReadOnlyList<Reaction> Top(IEnumerable<(Reaction Reaction, int Count)> counts, int max = ShownOnPost) =>
        counts.Where(c => c.Count > 0 && Enum.IsDefined(c.Reaction))
            .GroupBy(c => c.Reaction)
            .Select(g => (Reaction: g.Key, Count: g.Sum(c => c.Count)))
            .OrderByDescending(c => c.Count).ThenBy(c => c.Reaction)
            .Take(max)
            .Select(c => c.Reaction)
            .ToList();
}
