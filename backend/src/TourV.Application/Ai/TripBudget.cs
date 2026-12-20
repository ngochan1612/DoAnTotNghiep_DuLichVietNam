using TourV.Domain.Prices;

namespace TourV.Application.Ai;

/// <summary>
/// Reference cost of the AI02 draft, summed by the backend (the model never invents the total). Reference prices are per
/// person (ticket, dish, drink), so <paramref name="EstimatedCostPerPerson"/> is their sum and
/// <paramref name="EstimatedTotal"/> = per person × <paramref name="PeopleCount"/>, compared with the budget of the whole group.
/// </summary>
public sealed record DraftCostDto(long? Budget, long EstimatedTotal, int PricedItems, int UnpricedItems, bool OverBudget,
    long EstimatedCostPerPerson = 0, int PeopleCount = 1);

/// <summary>
/// AI02 budget ("Chi phí"): each place gets a reference price = community median (PR) of its main
/// item type. Places priced above one day of budget are not sent to the model; the total is summed here.
/// </summary>
public static class TripBudget
{
    public const long MinBudget = 50_000;
    public const long MaxBudget = 1_000_000_000;
    /// <summary>Number of people in the trip (AI02 "Số người"): 1 to 20, 1 when not sent.</summary>
    public const int MinPeople = 1;
    public const int MaxPeople = 20;

    /// <summary>The price that matters for a visit, by category: ticket, main dish, drink or one night.</summary>
    public static PriceItemType MainItemType(string categoryCode) => categoryCode switch
    {
        "food" => PriceItemType.Food,
        "cafe" => PriceItemType.Drink,
        "lodging" => PriceItemType.Room,
        _ => PriceItemType.Ticket,
    };

    /// <summary>
    /// Median of the main item type. Food and drink can substitute for another per-person meal estimate.
    /// Null without enough approved reports (≥ 5 in 6 months). Rounded to 1,000 VND.
    /// </summary>
    public static long? ReferencePrice(string categoryCode, IEnumerable<(PriceItemType Type, long Price)> approvedInWindow)
    {
        var medians = approvedInWindow
            .Where(x => x.Type == MainItemType(categoryCode) ||
                (categoryCode is "cafe" or "food" && x.Type is PriceItemType.Food or PriceItemType.Drink))
            .GroupBy(x => x.Type)
            .Select(g => (Type: g.Key, Summary: PriceStatistics.Compute(g.Select(x => x.Price).ToList())))
            .Where(x => x.Summary is not null)
            .ToList();
        if (medians.Count == 0) return null;
        var main = MainItemType(categoryCode);
        var pick = medians.FirstOrDefault(x => x.Type == main);
        var median = (pick.Summary ?? medians.OrderBy(x => x.Summary!.Median).First().Summary!).Median;
        return (long)Math.Round(median / 1000) * 1000;
    }

    /// <summary>Budget of one person for one day: the group budget split by people, then by days.</summary>
    public static long? PerPersonPerDay(long? budget, int days, int people = 1) =>
        budget is null ? null : budget / Math.Max(1, people) / Math.Max(1, days);

    /// <summary>
    /// A place whose reference price (per person) alone is above one person's budget for one day is left out
    /// (unknown prices stay).
    /// </summary>
    public static bool Affordable(long? referencePrice, long? budget, int days, int people = 1) =>
        referencePrice is null || PerPersonPerDay(budget, days, people) is not { } limit || referencePrice <= limit;

    public static DraftCostDto Summarise(IReadOnlyCollection<long?> priceOfEachItem, long? budget, int people = 1)
    {
        people = Math.Max(1, people);
        var perPerson = priceOfEachItem.Sum(p => p ?? 0);
        var total = perPerson * people;
        return new DraftCostDto(budget, total, priceOfEachItem.Count(p => p is not null), priceOfEachItem.Count(p => p is null),
            budget is not null && total > budget, perPerson, people);
    }
}
