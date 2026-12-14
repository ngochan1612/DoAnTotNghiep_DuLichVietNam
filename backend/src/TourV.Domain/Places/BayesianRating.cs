namespace TourV.Domain.Places;

/// <summary>
/// Displayed score = (v·R + m·C) / (v + m): v = number of reviews of the place, R = its average,
/// C = average over the whole system, m = 5. A place with few reviews is pulled toward C.
/// </summary>
public static class BayesianRating
{
    public const int DefaultMinimumVotes = 5;

    public static double Score(int votes, double average, double globalMean, int minimumVotes = DefaultMinimumVotes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(votes);
        ArgumentOutOfRangeException.ThrowIfNegative(minimumVotes);
        if (votes + minimumVotes == 0) return globalMean;
        return (votes * average + minimumVotes * globalMean) / (votes + minimumVotes);
    }
}
