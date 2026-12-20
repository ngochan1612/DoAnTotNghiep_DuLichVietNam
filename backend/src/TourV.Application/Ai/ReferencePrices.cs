using Microsoft.EntityFrameworkCore;
using TourV.Application.Abstractions;
using TourV.Domain.Prices;

namespace TourV.Application.Ai;

/// <summary>
/// Reference price of places for the AI features (AI02 budget, CB01 answers): the community median of the main item
/// type of the category (approved reports of the last 6 months, at least 5 of them). Never a price guessed by the model.
/// </summary>
public static class ReferencePrices
{
    public static async Task<Dictionary<Guid, long>> ForPlacesAsync(IAppDbContext db, IReadOnlyDictionary<Guid, string> categoryOf,
        DateOnly today, CancellationToken ct)
    {
        var ids = categoryOf.Keys.ToList();
        var since = PriceRules.WindowStart(today);
        var reports = await TourV.Application.Places.CommunityPrices.Reports(db)
            .Where(r => ids.Contains(r.PlaceId) && r.Status == PriceReportStatus.Approved && r.PaidAt >= since)
            .Select(r => new { r.PlaceId, r.ItemType, r.Price }).ToListAsync(ct);
        var prices = new Dictionary<Guid, long>();
        foreach (var g in reports.GroupBy(r => r.PlaceId))
            if (TripBudget.ReferencePrice(categoryOf[g.Key], g.Select(x => (x.ItemType, x.Price))) is { } price)
                prices[g.Key] = price;
        return prices;
    }
}
