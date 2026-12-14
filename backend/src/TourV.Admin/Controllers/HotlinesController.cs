using Microsoft.AspNetCore.Mvc;
using TourV.Admin.Models;
using TourV.Application.Admin;
using TourV.Application.Lookups;

namespace TourV.Admin.Controllers;

/// <summary>QT05: emergency directory (no number is hard-coded in the apps) and wrong-number reports.</summary>
public sealed class HotlinesController(IHotlineAdminService hotlines, ILookupService lookups) : AdminControllerBase
{
    public async Task<IActionResult> Index([FromQuery] AdminHotlineQuery query, CancellationToken ct) =>
        View(new HotlineListViewModel(await hotlines.ListAsync(query, ct), query, await lookups.GetProvincesAsync(ct)));

    public async Task<IActionResult> Create(CancellationToken ct) =>
        View("Edit", new HotlineFormViewModel(new HotlineEditModel(), await lookups.GetProvincesAsync(ct)));

    [HttpPost]
    public async Task<IActionResult> Create(HotlineEditModel form, CancellationToken ct)
    {
        form.Id = null;
        if (await TryAsync(() => hotlines.SaveAsync(form, ct), nameof(HotlineFormViewModel.Form)))
        {
            Success("Đã thêm số. Ứng dụng sẽ tải danh bạ mới ở lần đồng bộ tới.");
            return RedirectToAction(nameof(Index));
        }
        return View("Edit", new HotlineFormViewModel(form, await lookups.GetProvincesAsync(ct)));
    }

    public async Task<IActionResult> Edit(int id, CancellationToken ct) =>
        View(new HotlineFormViewModel(await hotlines.GetAsync(id, ct), await lookups.GetProvincesAsync(ct)));

    [HttpPost]
    public async Task<IActionResult> Edit(int id, HotlineEditModel form, CancellationToken ct)
    {
        form.Id = id;
        if (await TryAsync(() => hotlines.SaveAsync(form, ct), nameof(HotlineFormViewModel.Form)))
        {
            Success("Đã lưu. Ứng dụng sẽ tải danh bạ mới ở lần đồng bộ tới.");
            return RedirectToAction(nameof(Index));
        }
        return View(new HotlineFormViewModel(form, await lookups.GetProvincesAsync(ct)));
    }

    [HttpPost]
    public async Task<IActionResult> Verify(int id, string? returnUrl, CancellationToken ct)
    {
        await RunAsync(() => hotlines.MarkVerifiedAsync(id, ct), "Đã ghi nhận: số vừa được kiểm tra lại.");
        return BackTo(returnUrl, nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> SetActive(int id, bool active, string? returnUrl, CancellationToken ct)
    {
        await RunAsync(() => hotlines.SetActiveAsync(id, active, ct), active ? "Đã hiện lại số trong danh bạ." : "Đã ẩn số khỏi danh bạ.");
        return BackTo(returnUrl, nameof(Index));
    }

    public async Task<IActionResult> Reports(CancellationToken ct) => View(await hotlines.PendingReportsAsync(ct));

    [HttpPost]
    public async Task<IActionResult> ResolveReport(Guid id, bool fixedIt, CancellationToken ct)
    {
        await RunAsync(() => hotlines.ResolveReportAsync(id, fixedIt, ct), fixedIt ? "Đã đánh dấu là đã sửa." : "Đã bỏ qua báo cáo.");
        return RedirectToAction(nameof(Reports));
    }
}
