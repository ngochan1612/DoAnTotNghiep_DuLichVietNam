using System.Text.RegularExpressions;
using TourV.Domain.Common;

namespace TourV.Application.Places;

/// <summary>Search keys of province names, so "ho chi minh" or "Thanh Hoá" find the province (DD01).</summary>
public static partial class PlaceKeyword
{
    private static readonly string[] Prefixes = ["tp. ", "tp ", "thanh pho ", "tinh "];

    /// <summary>"TP. Hồ Chí Minh" -> "ho chi minh"; "Thanh Hóa" and "Thanh Hoá" -> "thanh hoa".</summary>
    public static string ProvinceKey(string name)
    {
        var key = TextNormalizer.ForSearch(name);
        foreach (var prefix in Prefixes)
            if (key.StartsWith(prefix, StringComparison.Ordinal)) return key[prefix.Length..];
        return key;
    }

    /// <summary>Search form of the words that name a tourist area in place names: "Khu du lịch …", "KDL …".</summary>
    public static readonly string[] TouristAreaKeys = ["khu du lich", "kdl"];

    /// <summary>
    /// DD01 (chốt 12/12/2026): "khu du lịch" / "KDL" in the query means places named as a tourist area. Returns the query
    /// without those words ("khu du lịch Đà Lạt" -> "Đà Lạt"), or null when the query does not ask for tourist areas.
    /// </summary>
    public static string? TouristAreaRest(string query)
    {
        var plain = TextNormalizer.ForSearch(query);
        if (!TouristAreaKeys.Any(k => (" " + plain + " ").Contains(" " + k + " ", StringComparison.Ordinal))) return null;
        return Spaces().Replace(TouristAreaWords().Replace(query, " "), " ").Trim();
    }

    [GeneratedRegex(@"(?<![\p{L}\d])(khu\s+du\s+l[iị]ch|kdl)(?![\p{L}\d])", RegexOptions.IgnoreCase)]
    private static partial Regex TouristAreaWords();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
