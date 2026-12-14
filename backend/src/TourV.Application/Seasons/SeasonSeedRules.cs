using TourV.Application.Places;
using TourV.Domain.Common;

namespace TourV.Application.Seasons;

/// <summary>
/// Rules of the season seed files (MU01): which existing row a seeded season replaces, which province a name means, and
/// which place keywords are too broad to pick places. Pure functions, unit tested.
/// </summary>
public static class SeasonSeedRules
{
    /// <summary>Old name of the storm seasons, before one season per province ("Mùa mưa bão Huế", "Mùa mưa bão Đà Nẵng"...).</summary>
    public const string FormerStormName = "Mùa mưa bão miền Trung";

    /// <summary>Places linked to a season from its keywords (the admin adds more in QT07).</summary>
    public const int MaxPlacesPerKeyword = 3;
    public const int MaxPlaces = 6;

    /// <summary>
    /// The same season under a longer name: every word of the old name is in the new one, accents and case ignored
    /// ("Mùa khô Phú Quốc" -> "Mùa khô biển đảo Phú Quốc", "Lễ hội chùa Hương" -> "Lễ hội Chùa Hương"), but not
    /// "Mùa lúa chín Mù Cang Chải" -> "Mùa lúa chín vùng cao Tây Bắc".
    /// </summary>
    public static bool SameSeason(string oldName, string newName)
    {
        var old = Words(oldName);
        return old.Count > 0 && old.IsSubsetOf(Words(newName));
    }

    /// <summary>Province id of a name of the current 34 provinces ("Huế", "TP. Hồ Chí Minh"), null otherwise.</summary>
    public static int? ProvinceId(string name, IReadOnlyDictionary<int, string> provinces)
    {
        var key = PlaceKeyword.ProvinceKey(name);
        foreach (var (id, provinceName) in provinces)
            if (PlaceKeyword.ProvinceKey(provinceName) == key) return id;
        return null;
    }

    /// <summary>A keyword naming a whole province (current or former, e.g. "Sơn La", "Hà Giang") would link any place of it.</summary>
    public static bool IsProvinceName(string keyword, IReadOnlyDictionary<int, string> provinces) =>
        ProvinceId(keyword, provinces) is not null || FormerProvinces.Find(PlaceKeyword.ProvinceKey(keyword)) is not null;

    private static HashSet<string> Words(string name) =>
        TextNormalizer.ForSearch(name).Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
}
