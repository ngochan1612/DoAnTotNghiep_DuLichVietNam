using Microsoft.AspNetCore.Mvc;
using TourV.Admin.Models;
using TourV.Application.Admin;
using TourV.Domain.Social;

namespace TourV.Admin.Controllers;

/// <summary>QT02: search users, lock/unlock, grant or remove the Admin role. QT08: warn an account.</summary>
public sealed class UsersController(IUserAdminService users) : AdminControllerBase
{
    public async Task<IActionResult> Index([FromQuery] AdminUserQuery query, CancellationToken ct) =>
        View(new UserListViewModel(await users.ListAsync(query, ct), query));

    public async Task<IActionResult> Details(Guid id, CancellationToken ct) => View(await users.GetAsync(id, ct));

    [HttpPost]
    public async Task<IActionResult> Lock(Guid id, string? returnUrl, CancellationToken ct)
    {
        await RunAsync(() => users.LockAsync(CurrentUserId, id, ct), "Đã khóa tài khoản và đăng xuất mọi thiết bị.");
        return BackTo(returnUrl, nameof(Details), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> Unlock(Guid id, string? returnUrl, CancellationToken ct)
    {
        await RunAsync(() => users.UnlockAsync(id, ct), "Đã mở khóa tài khoản.");
        return BackTo(returnUrl, nameof(Details), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> Warn(Guid id, ReportReason reason, string? note, CancellationToken ct)
    {
        await RunAsync(() => users.WarnAsync(CurrentUserId, id, reason, note, ct), "Đã gửi cảnh báo, người dùng nhận được thông báo.");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> SetAdmin(Guid id, bool isAdmin, string? returnUrl, CancellationToken ct)
    {
        await RunAsync(() => users.SetAdminAsync(CurrentUserId, id, isAdmin, ct), isAdmin ? "Đã cấp quyền quản trị." : "Đã gỡ quyền quản trị.");
        return BackTo(returnUrl, nameof(Details), new { id });
    }
}
