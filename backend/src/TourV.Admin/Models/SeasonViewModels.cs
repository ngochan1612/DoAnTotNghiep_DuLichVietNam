using TourV.Application.Admin;
using TourV.Application.Lookups;
using TourV.Domain.Seasons;

namespace TourV.Admin.Models;

public sealed record SeasonListViewModel(IReadOnlyList<AdminSeasonRow> Items, AdminSeasonQuery Query, IReadOnlyList<ProvinceDto> Provinces);

/// <param name="Search">Place search typed by the admin (null: no search yet).</param>
/// <param name="Found">Places of the season's province matching the search.</param>
public sealed record SeasonFormViewModel(
    SeasonEditModel Form, IReadOnlyList<AdminSeasonPlace> Places, IReadOnlyList<AdminSeasonReport> Reports, IReadOnlyList<ProvinceDto> Provinces,
    string? Search, IReadOnlyList<AdminSeasonPlace> Found)
{
    public bool IsNew => Form.Id is null;
}

public static partial class AdminText
{
    public static string SeasonKindText(SeasonKind k) => k switch
    {
        SeasonKind.Nature => "Thiên nhiên, cảnh sắc",
        SeasonKind.Flower => "Mùa hoa",
        SeasonKind.Harvest => "Mùa vụ (lúa chín, trái cây)",
        SeasonKind.Festival => "Lễ hội",
        SeasonKind.Food => "Ẩm thực theo mùa",
        SeasonKind.Hazard => "Thiên tai (cảnh báo)",
        _ => k.ToString(),
    };

    public static string SeasonStatusText(SeasonStatus s) => s switch
    {
        SeasonStatus.NotYet => "Chưa vào mùa",
        SeasonStatus.Starting => "Bắt đầu",
        SeasonStatus.Peak => "Cao điểm",
        SeasonStatus.Ending => "Sắp hết",
        SeasonStatus.Over => "Đã hết",
        _ => s.ToString(),
    };

    public static string Months(int start, int end) => start == end ? $"Tháng {start}" : $"Tháng {start} – {end}";
}

public static partial class AdminText
{
    public static string PlaceInfoFieldText(TourV.Domain.Places.PlaceInfoField f) => f switch
    {
        TourV.Domain.Places.PlaceInfoField.Name => "Tên",
        TourV.Domain.Places.PlaceInfoField.Address => "Địa chỉ",
        TourV.Domain.Places.PlaceInfoField.Location => "Vị trí trên bản đồ",
        TourV.Domain.Places.PlaceInfoField.OpeningHours => "Giờ mở cửa",
        TourV.Domain.Places.PlaceInfoField.Category => "Danh mục",
        TourV.Domain.Places.PlaceInfoField.Closed => "Đã đóng cửa",
        _ => "Khác",
    };
}
