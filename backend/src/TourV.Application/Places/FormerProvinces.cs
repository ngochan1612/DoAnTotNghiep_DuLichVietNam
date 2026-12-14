using TourV.Domain.Common;

namespace TourV.Application.Places;

/// <summary>
/// Provinces merged in 2025 -> current province, with the centre of their former capital. People still search and talk
/// with the old names ("Hà Giang", "Bình Dương"): the place search (DD01) and the chatbot (CB01) map them to the places
/// within <see cref="RadiusKm"/> of that centre in the current province.
/// </summary>
public static class FormerProvinces
{
    public const double RadiusKm = 60;

    public static readonly IReadOnlyList<(string Name, int ProvinceId, double Lat, double Lng)> All =
    [
        ("Bình Dương", 79, 10.98, 106.65), ("Bà Rịa", 79, 10.50, 107.17),
        ("Hà Giang", 8, 22.82, 104.98), ("Yên Bái", 15, 21.72, 104.91), ("Bắc Kạn", 19, 22.15, 105.83),
        ("Hòa Bình", 25, 20.81, 105.34), ("Hoà Bình", 25, 20.81, 105.34), ("Vĩnh Phúc", 25, 21.31, 105.60),
        ("Bắc Giang", 24, 21.27, 106.19), ("Hải Dương", 31, 20.94, 106.33), ("Thái Bình", 33, 20.45, 106.34),
        ("Hà Nam", 37, 20.54, 105.91), ("Nam Định", 37, 20.42, 106.17), ("Quảng Bình", 44, 17.47, 106.62),
        ("Quảng Nam", 48, 15.57, 108.47), ("Kon Tum", 51, 14.35, 108.00), ("Bình Định", 52, 13.78, 109.22),
        ("Ninh Thuận", 56, 11.57, 108.99), ("Phú Yên", 66, 13.09, 109.30), ("Đắk Nông", 68, 12.00, 107.69),
        ("Bình Thuận", 68, 10.93, 108.10), ("Bình Phước", 75, 11.53, 106.89), ("Long An", 80, 10.54, 106.41),
        ("Tiền Giang", 82, 10.36, 106.36), ("Bến Tre", 86, 10.24, 106.38), ("Trà Vinh", 86, 9.93, 106.34),
        ("Kiên Giang", 91, 10.01, 105.08), ("Sóc Trăng", 92, 9.60, 105.97), ("Hậu Giang", 92, 9.78, 105.47),
        ("Bạc Liêu", 96, 9.29, 105.72),
    ];

    private static readonly Dictionary<string, (string Name, int ProvinceId, double Lat, double Lng)> ByKey = All
        .GroupBy(f => TextNormalizer.ForSearch(f.Name)).ToDictionary(g => g.Key, g => g.First());

    /// <summary>The former province whose whole name is this search key ("ha giang"), null otherwise.</summary>
    public static (string Name, int ProvinceId, double Lat, double Lng)? Find(string searchKey) =>
        ByKey.TryGetValue(searchKey, out var f) ? f : null;
}
