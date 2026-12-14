using TourV.Domain.Common;
namespace TourV.Application.Places;

/// <summary>Result of mapping OSM tags: category code (Categories.Code), tag codes (Tags.Code), outdoor flag.</summary>
public sealed record OsmMapping(string CategoryCode, IReadOnlyList<string> TagCodes, bool IsOutdoor);

/// <summary>
/// OSM tags -> TourV category:
/// amenity=cafe -> Cà phê; amenity=restaurant -> Ẩm thực; tourism=hotel|guest_house|hostel -> Lưu trú;
/// tourism=museum -> Văn hóa – Lịch sử; tourism=attraction|viewpoint -> Tham quan;
/// amenity=marketplace (chợ, chợ đêm; chốt 12/12/2026) -> Tham quan, thẻ local-food.
/// Added so the "Thiên nhiên" and "Văn hóa – Lịch sử" categories are not empty: natural=*, boundary=national_park
/// -> Thiên nhiên; historic=*, amenity=place_of_worship -> Văn hóa – Lịch sử.
/// amenity=hospital|clinic|police|fuel -> emergency facilities (hidden categories used by the emergency directory, AT03).
/// </summary>
public static class OsmPlaceMapper
{
    public static class Categories
    {
        public const string Sightseeing = "sightseeing";
        public const string Food = "food";
        public const string Cafe = "cafe";
        public const string Lodging = "lodging";
        public const string Nature = "nature";
        public const string CultureHistory = "culture-history";
        public const string Hospital = "hospital";
        public const string Clinic = "clinic";
        public const string Police = "police";
        public const string Fuel = "fuel";
    }

    public static OsmMapping? Map(IReadOnlyDictionary<string, string> tags)
    {
        string? Get(string key) => tags.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;

        var amenity = Get("amenity");
        var tourism = Get("tourism");
        var historic = Get("historic");
        var natural = Get("natural");
        var boundary = Get("boundary");
        var leisure = Get("leisure");

        // Emergency facilities (AT03: "5 cơ sở hỗ trợ gần nhất").
        switch (amenity)
        {
            case "hospital": return new(Categories.Hospital, [], false);
            case "clinic" or "doctors": return new(Categories.Clinic, [], false);
            case "police": return new(Categories.Police, [], false);
            case "fuel": return new(Categories.Fuel, [], false);
        }

        // Most specific first.
        if (amenity == "cafe") return new(Categories.Cafe, ["coffee"], false);
        if (amenity == "restaurant")
        {
            var cuisine = Get("cuisine");
            var local = cuisine is null || cuisine.Contains("vietnam", StringComparison.OrdinalIgnoreCase)
                        || cuisine.Contains("regional", StringComparison.OrdinalIgnoreCase)
                        || cuisine.Contains("noodle", StringComparison.OrdinalIgnoreCase);
            return new(Categories.Food, local ? ["local-food"] : [], false);
        }
        // Lodging is a category only: hotels and guest houses are not a travel interest (TK04), so no tag.
        if (tourism is "hotel" or "guest_house" or "hostel") return new(Categories.Lodging, [], false);

        if (boundary == "national_park" || leisure == "nature_reserve")
            return new(Categories.Nature, ["national-park"], true);
        if (natural is not null)
        {
            string[] t = natural switch
            {
                "beach" => ["beach"],
                "waterfall" => ["waterfall"],
                "cave_entrance" => ["cave"],
                "bay" or "island" => ["island"],
                "peak" or "volcano" or "ridge" => ["mountain"],
                _ => [],
            };
            if (t.Length > 0 || natural is "wood" or "wetland" or "water" or "spring") return new(Categories.Nature, t, true);
        }
        if (Get("waterway") == "waterfall") return new(Categories.Nature, ["waterfall"], true);
        if (Get("place") is "island" or "islet") return new(Categories.Nature, ["island"], true);

        if (tourism == "museum") return new(Categories.CultureHistory, ["museum"], false);
        if (amenity == "place_of_worship")
            return new(Categories.CultureHistory, historic is null ? ["religious"] : ["religious", "heritage"], false);
        if (historic is not null && historic != "no")
        {
            var outdoor = historic is "archaeological_site" or "battlefield" or "monument" or "memorial" or "fort" or "citadel";
            return new(Categories.CultureHistory, ["heritage"], outdoor);
        }
        if (amenity == "theatre") return new(Categories.CultureHistory, ["landmark"], false);

        if (tourism == "viewpoint") return new(Categories.Sightseeing, ["viewpoint"], true);
        if (tourism is "attraction" or "artwork" or "theme_park" or "zoo" or "aquarium")
        {
            var outdoor = tourism is "theme_park" or "zoo" || leisure is "park" or "garden";
            return new(Categories.Sightseeing, ["landmark"], outdoor);
        }
        // Markets (chợ, chợ đêm): travellers go there to look around and eat local food. After the attraction rule, so a
        // market tagged tourism=attraction (Chợ Bến Thành) keeps its landmark tag.
        if (amenity == "marketplace") return new(Categories.Sightseeing, ["local-food"], false);
        // City parks and gardens (the national query only asks for well-known ones, with a Wikidata item).
        if (leisure is "park" or "garden") return new(Categories.Sightseeing, [], true);
        return null;
    }

    /// <summary>Same name within this distance: one place mapped several times (a market's node, building and area).</summary>
    public const double DuplicateMeters = 300;

    /// <summary>
    /// Indexes of the elements to keep when several have the same name (search form) within <see cref="DuplicateMeters"/>:
    /// the best one of each cluster (highest score, then relation, way, node). Pure, unit tested.
    /// </summary>
    public static IReadOnlyList<int> KeepDistinct(IReadOnlyList<(string Key, double Lat, double Lng, double Score, string OsmId)> items)
    {
        static int Kind(string osmId) => osmId.StartsWith("relation", StringComparison.Ordinal) ? 0 : osmId.StartsWith("way", StringComparison.Ordinal) ? 1 : 2;
        var order = Enumerable.Range(0, items.Count)
            .OrderByDescending(i => items[i].Score).ThenBy(i => Kind(items[i].OsmId)).ThenBy(i => items[i].OsmId, StringComparer.Ordinal);
        var kept = new List<int>();
        var byKey = new Dictionary<string, List<int>>();
        foreach (var i in order)
        {
            var it = items[i];
            if (!byKey.TryGetValue(it.Key, out var same)) byKey[it.Key] = same = [];
            if (same.Any(k => Geo.HaversineMeters(items[k].Lat, items[k].Lng, it.Lat, it.Lng) < DuplicateMeters)) continue;
            same.Add(i);
            kept.Add(i);
        }
        return kept.Order().ToList();
    }

    /// <summary>Vietnamese name first.</summary>
    public static string? Name(IReadOnlyDictionary<string, string> tags) =>
        (tags.TryGetValue("name:vi", out var vi) && !string.IsNullOrWhiteSpace(vi) ? vi
            : tags.TryGetValue("name", out var n) ? n : null)?.Trim();

    /// <summary>
    /// Other names people search for: alt_name ("Hồ Gươm"), old_name, short_name, local and English names, and "name"
    /// when the Vietnamese name came from name:vi. OSM separates several values with ";".
    /// </summary>
    public static IEnumerable<string> AlternativeNames(IReadOnlyDictionary<string, string> tags)
    {
        string[] keys = ["name", "alt_name", "alt_name:vi", "old_name", "old_name:vi", "short_name", "loc_name", "official_name", "name:en"];
        foreach (var key in keys)
        {
            if (!tags.TryGetValue(key, out var value)) continue;
            foreach (var part in value.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                yield return part;
        }
    }

    public static string? Address(IReadOnlyDictionary<string, string> tags)
    {
        string? Get(string key) => tags.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;
        if (Get("addr:full") is { } full) return full;
        var street = string.Join(' ', new[] { Get("addr:housenumber"), Get("addr:street") }.Where(s => s is not null));
        var parts = new[] { street, Get("addr:subdistrict") ?? Get("addr:ward") ?? Get("addr:quarter"),
                Get("addr:district"), Get("addr:city") ?? Get("addr:province") }
            .Where(s => !string.IsNullOrWhiteSpace(s)).Distinct().ToList();
        return parts.Count == 0 ? null : string.Join(", ", parts);
    }

    /// <summary>How "notable" an object looks; used to keep the top N per province for the national data set.</summary>
    public static double NotabilityScore(IReadOnlyDictionary<string, string> tags)
    {
        var score = 0.0;
        if (tags.TryGetValue("wikipedia", out var wp)) score += wp.StartsWith("vi:", StringComparison.Ordinal) ? 3 : 2;
        if (tags.ContainsKey("wikidata")) score += 2;
        if (tags.ContainsKey("wikimedia_commons") || tags.ContainsKey("image")) score += 1;
        if (tags.ContainsKey("tourism")) score += 1;
        if (tags.ContainsKey("heritage")) score += 1;
        if (tags.ContainsKey("opening_hours")) score += 0.5;
        if (tags.ContainsKey("name:en")) score += 0.5;
        return score + Math.Min(tags.Count, 40) / 100.0;
    }
}
