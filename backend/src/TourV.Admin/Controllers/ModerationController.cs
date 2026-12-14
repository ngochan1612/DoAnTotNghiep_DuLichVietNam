using Microsoft.AspNetCore.Mvc;
using TourV.Application.Admin;
using TourV.Application.Places;
using TourV.Domain.Social;

namespace TourV.Admin.Controllers;

/// <summary>QT03: moderation queue: violation reports (XH06), price reports flagged as outliers (PR), wrong place information (DD06).</summary>
public sealed class ModerationController(IModerationService moderation, IPlaceInfoReportService placeInfo) : AdminControllerBase
{
    public const int PageSize = 20;

    public async Task<IActionResult> Index(int page = 1, CancellationToken ct = default) =>
        View(await moderation.ReportsAsync(page, PageSize, ct));

    [HttpPost]
    public async Task<IActionResult> Resolve(ReportTargetType type, Guid targetId, ModerationAction action, string? note, int page,
        CancellationToken ct)
    {
        var done = action == ModerationAction.Hide
            ? type == ReportTargetType.User ? "Đã khóa tài khoản bị báo cáo." : "Đã ẩn nội dung và báo cho tác giả."
            : "Đã bỏ qua các báo cáo.";
        await RunAsync(() => moderation.ResolveAsync(CurrentUserId, type, targetId, action, note, ct), done);
        return RedirectToAction(nameof(Index), new { page });
    }

    public async Task<IActionResult> Prices(int page = 1, CancellationToken ct = default) =>
        View(await moderation.PricesAsync(page, PageSize, ct));

    [HttpPost]
    public async Task<IActionResult> Price(Guid id, bool approve, string? note, int page, CancellationToken ct)
    {
        await RunAsync(() => moderation.ModeratePriceAsync(id, approve, note, ct),
            approve ? "Đã duyệt báo giá: giá này được tính vào thống kê." : "Đã từ chối báo giá.");
        return RedirectToAction(nameof(Prices), new { page });
    }

    public async Task<IActionResult> PlaceInfo(int page = 1, CancellationToken ct = default) =>
        View(await placeInfo.PendingAsync(page, PageSize, ct));

    [HttpPost]
    public async Task<IActionResult> ResolvePlaceInfo(Guid id, bool fixedIt, int page, CancellationToken ct)
    {
        await RunAsync(() => placeInfo.ResolveAsync(id, fixedIt, ct),
            fixedIt ? "Đã đánh dấu đã sửa (các báo cáo cùng mục của địa điểm này cũng được đóng)." : "Đã bỏ qua báo cáo.");
        return RedirectToAction(nameof(PlaceInfo), new { page });
    }
}
