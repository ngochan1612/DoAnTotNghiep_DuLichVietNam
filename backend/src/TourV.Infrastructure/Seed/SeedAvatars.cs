using TourV.Infrastructure.Osm;

namespace TourV.Infrastructure.Seed;

/// <summary>
/// Avatars of the demo and sample accounts: landscape and food photos of Viet Nam from Wikimedia Commons, CC0 or public
/// domain only (license read from the Commons API on 13/12/2026). No portraits: a demo account must not show the face of a
/// real person. Linked directly (Special:FilePath), not downloaded.
/// </summary>
public static class SeedAvatars
{
    public sealed record Avatar(string Key, string File, string Author, string License);

    public static readonly IReadOnlyList<Avatar> All =
    [
        new("goi-cuon", "Gỏi cuốn.jpg", "Tran Hai Duong", "CC0"),
        new("sapa-terraces", "Rice terraces in Sapa, Vietnam.jpg", "Eerin25", "CC0"),
        new("vn-food", "Vietnamese food in Tokyo.jpg", "Syced", "CC0"),
        new("chua-cau", "Chua_Cau_Hoi_An.jpg", "Pham Quoc Hung", "Public domain"),
        new("ha-long-1", "Ha Long bay tourism.jpg", "Syced", "CC0"),
        new("banh-xeo", "Crispy Vietnamese Pancake (Banh Xeo) - Xin Chao, Eastbourne 2026-08-14 (1).jpg", "Andy Li", "CC0"),
        new("da-lat", "Da Lat 01.jpg", "Diane Selwyn", "Public domain"),
        new("da-lat-cathedral", "Cathedral of Da Lat 05.jpg", "Diane Selwyn", "Public domain"),
        new("hoi-an-lanterns", "LANTERNS OF HOI AN 02.jpg", "Deba Prasad Roy", "CC0"),
        new("ha-long-3", "Ha Long bay tourism 3.jpg", "Syced", "CC0"),
        new("da-lat-station", "Da Lat train station 02.JPG", "Diane Selwyn", "Public domain"),
        new("ha-long-9", "Ha Long bay tourism 9.jpg", "Syced", "CC0"),
    ];

    private static readonly Dictionary<string, Avatar> ByKey = All.ToDictionary(a => a.Key);

    /// <summary>Avatars are shown at most 96 px wide in the app; 256 px keeps them sharp on dense screens.</summary>
    public static string Url(Avatar a) => WikiEnricher.CommonsImageUrl(a.File).Replace("?width=1024", "?width=256");

    public static string? UrlOf(string? key) => key is not null && ByKey.TryGetValue(key, out var a) ? Url(a) : null;

    /// <summary>Round-robin by account number (demo001 → first avatar), so neighbours in a list never share one.</summary>
    public static string ForIndex(int index) => Url(All[((index % All.Count) + All.Count) % All.Count]);

    /// <summary>The number in demoNNN@demo.tourv.local, or a stable hash of the e-mail for other demo-domain accounts.</summary>
    public static string ForEmail(string email)
    {
        var local = email.Split('@')[0];
        if (local.StartsWith("demo", StringComparison.Ordinal) && int.TryParse(local[4..], out var n)) return ForIndex(n - 1);
        var hash = 0;
        foreach (var ch in local) hash = unchecked(hash * 31 + ch);
        return ForIndex(hash);
    }
}
