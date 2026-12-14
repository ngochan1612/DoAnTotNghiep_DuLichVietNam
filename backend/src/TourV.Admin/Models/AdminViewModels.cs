using TourV.Application.Admin;
using TourV.Application.Common;
using TourV.Application.Lookups;
using TourV.Domain.Common;
using TourV.Domain.Prices;
using TourV.Domain.Safety;
using TourV.Domain.Social;

namespace TourV.Admin.Models;

public sealed record UserListViewModel(PagedResult<AdminUserRow> Result, AdminUserQuery Query);

/// <summary>QT08: one tab of the content page (posts, comments or reviews).</summary>
public sealed record ContentListViewModel<T>(PagedResult<T> Result, AdminContentQuery Query);

public sealed record HotlineListViewModel(HotlineAdminOverview Overview, AdminHotlineQuery Query, IReadOnlyList<ProvinceDto> Provinces);

public sealed record HotlineFormViewModel(HotlineEditModel Form, IReadOnlyList<ProvinceDto> Provinces)
{
    public bool IsNew => Form.Id is null;
}

/// <summary>Paging links shared by the admin lists.</summary>
public sealed record PagerModel(int Page, int Size, int Total, Func<int, string> UrlFor, string Unit)
{
    public int Pages => Math.Max(1, (int)Math.Ceiling(Total / (double)Size));
}

public static partial class AdminText
{
    public static string Target(ReportTargetType t) => t switch
    {
        ReportTargetType.Post => "Bài viết",
        ReportTargetType.Comment => "Bình luận",
        ReportTargetType.Review => "Đánh giá",
        ReportTargetType.User => "Người dùng",
        _ => t.ToString(),
    };

    public static string Reason(ReportReason r) => r switch
    {
        ReportReason.Spam => "Spam",
        ReportReason.Inappropriate => "Không phù hợp",
        ReportReason.Harassment => "Quấy rối",
        ReportReason.FalseInformation => "Sai sự thật",
        ReportReason.Scam => "Lừa đảo",
        ReportReason.Other => "Khác",
        _ => r.ToString(),
    };

    public static string ReportStatusText(ReportStatus s) => s switch
    {
        ReportStatus.Pending => "Chờ xử lý",
        ReportStatus.Resolved => "Đã xử lý",
        ReportStatus.Dismissed => "Bỏ qua",
        _ => s.ToString(),
    };

    public static string HotlineTypeText(HotlineType t) => t switch
    {
        HotlineType.National => "Khẩn cấp quốc gia",
        HotlineType.ProvinceTourism => "Du lịch của tỉnh",
        HotlineType.Other => "Khác",
        _ => t.ToString(),
    };

    public static string PriceType(PriceItemType t) => t switch
    {
        PriceItemType.Ticket => "Vé tham quan",
        PriceItemType.Food => "Đồ ăn",
        PriceItemType.Drink => "Đồ uống",
        PriceItemType.Parking => "Gửi xe",
        PriceItemType.Room => "Phòng nghỉ",
        PriceItemType.Transport => "Di chuyển",
        PriceItemType.Rental => "Thuê đồ",
        _ => "Khác",
    };

    public static string Vnd(double v) => v.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("vi-VN")) + " đ";

    public static string UserFilter(AdminUserFilter f) => f switch
    {
        AdminUserFilter.All => "Tất cả",
        AdminUserFilter.Locked => "Đã khóa",
        AdminUserFilter.Admins => "Quản trị viên",
        AdminUserFilter.Unverified => "Chưa xác thực email",
        AdminUserFilter.Deleted => "Đã xóa tài khoản",
        _ => f.ToString(),
    };

    public static string ContentFilterText(ContentFilter f) => f switch
    {
        ContentFilter.Reported => "Đang bị báo cáo",
        ContentFilter.Hidden => "Đang ẩn",
        _ => "Tất cả",
    };

    public static string VisibilityText(Visibility v) => v switch
    {
        Visibility.Public => "Công khai",
        Visibility.Followers => "Người theo dõi",
        _ => "Chỉ mình tôi",
    };

    public static string Day(DateTime utc) => TourV.Domain.Common.VietnamTime.ToLocal(utc).ToString("dd/MM/yyyy");
}

/// <summary>Trạng thái trống có hướng dẫn (Views/Shared/_EmptyState.cshtml). Done = hàng chờ đã xử lý hết.</summary>
public sealed record EmptyStateModel(string Title, string? Message = null, bool Done = false, string? ActionLabel = null, string? ActionUrl = null);
