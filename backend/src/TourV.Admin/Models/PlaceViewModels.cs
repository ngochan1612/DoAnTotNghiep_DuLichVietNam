using TourV.Application.Common;
using TourV.Application.Lookups;
using TourV.Application.Places;
using TourV.Domain.Places;

namespace TourV.Admin.Models;

public sealed record PlaceListViewModel(
    PagedResult<AdminPlaceRow> Result,
    AdminPlaceQuery Query,
    IReadOnlyList<ProvinceDto> Provinces,
    IReadOnlyList<CategoryDto> Categories,
    PlaceCounts Counts);

public sealed record PlaceFormViewModel(
    PlaceEditModel Form,
    AdminPlaceDetail? Detail,
    IReadOnlyList<ProvinceDto> Provinces,
    IReadOnlyList<CategoryDto> Categories,
    IReadOnlyList<TagDto> Tags)
{
    public bool IsNew => Form.Id is null;
}

public sealed record CategoryListViewModel(IReadOnlyList<AdminCategoryRow> Categories, CategoryEditModel Form);

/// <summary>Vietnamese labels for enums shown in the admin site.</summary>
public static partial class AdminText
{
    public static string Status(PlaceStatus s) => s switch
    {
        PlaceStatus.Pending => "Chờ duyệt",
        PlaceStatus.Approved => "Đã duyệt",
        PlaceStatus.Rejected => "Từ chối",
        _ => s.ToString(),
    };

    public static string StatusBadge(PlaceStatus s) => s switch
    {
        PlaceStatus.Pending => "text-bg-warning",
        PlaceStatus.Approved => "text-bg-success",
        _ => "text-bg-secondary",
    };

    public static string Source(PlaceSource s) => s switch
    {
        PlaceSource.Osm => "OpenStreetMap",
        PlaceSource.Manual => "Quản trị viên",
        PlaceSource.User => "Người dùng đề xuất",
        _ => s.ToString(),
    };

    public static string Local(DateTime utc) => TourV.Domain.Common.VietnamTime.ToLocal(utc).ToString("dd/MM/yyyy HH:mm");
}
