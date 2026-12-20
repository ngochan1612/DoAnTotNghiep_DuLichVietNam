using TourV.Domain.Common;
using TourV.Domain.Prices;

namespace TourV.Application.Places;

/// <summary>Kind of place a default reference price applies to (chốt 09/12/2026).</summary>
public enum DefaultPriceGroup : byte { Eatery = 0, Cafe = 1, Restaurant = 2, Attraction = 3, LodgingNight = 4 }

/// <summary>
/// One row of data/seed/default-reference-prices.json: a typical price range (VND) for a kind of place, filled in by
/// the project owner with its source. Shown only as "Giá tham khảo", never mixed with community prices.
/// </summary>
public sealed record DefaultPriceRange(DefaultPriceGroup Group, long Min, long Max, string Unit, string? Source, string? SourceUrl, DateOnly? VerifiedAt = null);

public interface IDefaultPriceTable
{
    /// <summary>Only complete, valid rows (a row with an empty price is left out).</summary>
    IReadOnlyList<DefaultPriceRange> Items { get; }
}

/// <summary>
/// Default reference prices (chốt 09/12/2026): used only when a place has no community price and no area estimate.
/// Pure, unit tested.
/// </summary>
public static class DefaultPriceRules
{
    /// <summary>Whole words (unaccented) in the name of a food place that make it a restaurant rather than an eatery.</summary>
    public static readonly string[] RestaurantWords = ["nha hang", "restaurant", "buffet"];

    /// <summary>Group of a place from its category code and name; null for categories without default prices.</summary>
    public static DefaultPriceGroup? GroupFor(string? categoryCode, string? name) => categoryCode switch
    {
        "food" => IsRestaurant(name) ? DefaultPriceGroup.Restaurant : DefaultPriceGroup.Eatery,
        "cafe" => DefaultPriceGroup.Cafe,
        "sightseeing" or "nature" or "culture-history" => DefaultPriceGroup.Attraction,
        "lodging" => DefaultPriceGroup.LodgingNight,
        _ => null,
    };

    public static bool IsRestaurant(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        var padded = " " + System.Text.RegularExpressions.Regex.Replace(TextNormalizer.ForSearch(name), "[^a-z0-9]+", " ").Trim() + " ";
        return RestaurantWords.Any(w => padded.Contains(" " + w + " ", StringComparison.Ordinal));
    }

    public static DefaultPriceRange? Find(IReadOnlyList<DefaultPriceRange> items, DefaultPriceGroup? group) =>
        group is null ? null : items.FirstOrDefault(i => i.Group == group);

    /// <summary>A row is used only when both prices are set, positive, in order and within the price limit.</summary>
    public static bool IsValid(long? min, long? max) =>
        min is > 0 && max is > 0 && min <= max && max <= PriceRules.MaxPrice;
}
