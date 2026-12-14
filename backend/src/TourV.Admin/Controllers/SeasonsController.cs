using Microsoft.AspNetCore.Mvc;
using TourV.Admin.Models;
using TourV.Application.Admin;
using TourV.Application.Lookups;

namespace TourV.Admin.Controllers;

/// <summary>QT07: tourism and hazard seasons, their places, and the visitors' season reports.</summary>
public sealed class SeasonsController(ISeasonAdminService seasons, ILookupService lookups) : AdminControllerBase
{
    public async Task<IActionResult> Index([FromQuery] AdminSeasonQuery query, CancellationToken ct) =>
        View(new SeasonListViewModel(await seasons.ListAsync(query, ct), query, await lookups.GetProvincesAsync(ct)));

    public async Task<IActionResult> Create(CancellationToken ct) =>
        View("Edit", new SeasonFormViewModel(new SeasonEditModel(), [], [], await lookups.GetProvincesAsync(ct), null, []));

    [HttpPost]
    public async Task<IActionResult> Create(SeasonEditModel form, CancellationToken ct)
    {
        form.Id = null;
        Guid id = default;
        if (await TryAsync(async () => id = await seasons.SaveAsync(form, ct), nameof(SeasonFormViewModel.Form)))
        {
            Success("Đã thêm mùa. Hãy gắn các địa điểm của mùa ở bên dưới.");
            return RedirectToAction(nameof(Edit), new { id });
        }
        return View("Edit", new SeasonFormViewModel(form, [], [], await lookups.GetProvincesAsync(ct), null, []));
    }

    /// <param name="q">Search of places of the season's province to add (by name, without accents).</param>
    public async Task<IActionResult> Edit(Guid id, string? q, CancellationToken ct)
    {
        var detail = await seasons.GetAsync(id, ct);
        var found = q is null ? [] : await seasons.SearchPlacesAsync(detail.Form.ProvinceId!.Value, q, ct);
        return View(new SeasonFormViewModel(detail.Form, detail.Places, detail.Reports, await lookups.GetProvincesAsync(ct), q, found));
    }

    [HttpPost]
    public async Task<IActionResult> Edit(Guid id, SeasonEditModel form, CancellationToken ct)
    {
        form.Id = id;
        if (await TryAsync(() => seasons.SaveAsync(form, ct), nameof(SeasonFormViewModel.Form)))
        {
            Success("Đã lưu mùa.");
            return RedirectToAction(nameof(Edit), new { id });
        }
        var detail = await seasons.GetAsync(id, ct);
        return View(new SeasonFormViewModel(form, detail.Places, detail.Reports, await lookups.GetProvincesAsync(ct), null, []));
    }

    [HttpPost]
    public async Task<IActionResult> SetActive(Guid id, bool active, string? returnUrl, CancellationToken ct)
    {
        await RunAsync(() => seasons.SetActiveAsync(id, active, ct), active ? "Đã hiện mùa trong ứng dụng." : "Đã ẩn mùa khỏi ứng dụng.");
        return BackTo(returnUrl, nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> AddPlace(Guid id, Guid placeId, string? q, CancellationToken ct)
    {
        await RunAsync(() => seasons.AddPlaceAsync(id, placeId, ct), "Đã gắn địa điểm vào mùa.");
        return RedirectToAction(nameof(Edit), new { id, q });
    }

    [HttpPost]
    public async Task<IActionResult> RemovePlace(Guid id, Guid placeId, CancellationToken ct)
    {
        await RunAsync(() => seasons.RemovePlaceAsync(id, placeId, ct), "Đã bỏ địa điểm khỏi mùa.");
        return RedirectToAction(nameof(Edit), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> HideReport(Guid id, Guid reportId, bool hidden, CancellationToken ct)
    {
        await RunAsync(() => seasons.SetReportHiddenAsync(reportId, hidden, ct), hidden ? "Đã ẩn báo cáo." : "Đã hiện lại báo cáo.");
        return RedirectToAction(nameof(Edit), new { id });
    }
}
