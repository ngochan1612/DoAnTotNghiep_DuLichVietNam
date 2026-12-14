using Microsoft.AspNetCore.Mvc;
using TourV.Admin.Models;
using TourV.Application.Common;
using TourV.Application.Lookups;
using TourV.Application.Places;
using TourV.Domain.Places;

namespace TourV.Admin.Controllers;

/// <summary>QT04: manage places and approve or reject user proposals (DD05).</summary>
public sealed class PlacesController(IPlaceAdminService places, ILookupService lookups, IPlaceService publicPlaces) : AdminControllerBase
{
    public async Task<IActionResult> Index([FromQuery] AdminPlaceQuery query, CancellationToken ct)
    {
        var result = await places.ListAsync(query, ct);
        return View(new PlaceListViewModel(result, query, await lookups.GetProvincesAsync(ct), await lookups.GetCategoriesAsync(ct, includeEmergency: true),
            await places.CountAsync(ct)));
    }

    /// <summary>The moderation queue: pending proposals first.</summary>
    public IActionResult Pending() => RedirectToAction(nameof(Index), new { Status = PlaceStatus.Pending });

    public async Task<IActionResult> Create(CancellationToken ct) =>
        View("Edit", await FormAsync(new PlaceEditModel { Latitude = 10.7769, Longitude = 106.7009 }, null, ct));

    [HttpPost]
    public async Task<IActionResult> Create(PlaceEditModel form, CancellationToken ct)
    {
        Guid id = default;
        if (await TryAsync(async () => id = await places.CreateAsync(form, ct), nameof(PlaceFormViewModel.Form)))
        {
            Success("Đã thêm địa điểm.");
            return RedirectToAction(nameof(Edit), new { id });
        }
        return View("Edit", await FormAsync(form, null, ct));
    }

    public async Task<IActionResult> Edit(Guid id, CancellationToken ct)
    {
        var detail = await places.GetAsync(id, ct);
        return View(await FormAsync(detail.Form, detail, ct));
    }

    [HttpPost]
    public async Task<IActionResult> Edit(Guid id, PlaceEditModel form, CancellationToken ct)
    {
        form.Id = id;
        if (await TryAsync(() => places.UpdateAsync(form, ct), nameof(PlaceFormViewModel.Form)))
        {
            Success("Đã lưu thay đổi.");
            return RedirectToAction(nameof(Edit), new { id });
        }
        return View(await FormAsync(form, await places.GetAsync(id, ct), ct));
    }

    [HttpPost]
    public async Task<IActionResult> Approve(Guid id, string? returnUrl, CancellationToken ct)
    {
        await RunAsync(() => places.ApproveAsync(id, ct), "Đã duyệt địa điểm.");
        return Back(returnUrl, id);
    }

    [HttpPost]
    public async Task<IActionResult> Reject(Guid id, string note, string? returnUrl, CancellationToken ct)
    {
        await RunAsync(() => places.RejectAsync(id, note, ct), "Đã từ chối đề xuất.");
        return Back(returnUrl, id);
    }

    [HttpPost]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await RunAsync(() => places.DeleteAsync(id, ct), "Đã ẩn địa điểm (xóa mềm). Có thể khôi phục.");
        return RedirectToAction(nameof(Edit), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> Restore(Guid id, CancellationToken ct)
    {
        await RunAsync(() => places.RestoreAsync(id, ct), "Đã khôi phục địa điểm.");
        return RedirectToAction(nameof(Edit), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> AddImage(Guid id, string url, string? attribution, string? sourceUrl, CancellationToken ct)
    {
        await RunAsync(() => places.AddImageAsync(id, new AddImageRequest(url, attribution, sourceUrl), ct), "Đã thêm ảnh.");
        return RedirectToAction(nameof(Edit), new { id });
    }

    private const int MaxUploadFiles = 10;

    /// <summary>QT04: photos from the admin's computer, several at once; each is checked and stored without EXIF.</summary>
    [HttpPost]
    [RequestSizeLimit(MaxUploadFiles * ImageUpload.MaxMb * 1024L * 1024 + 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxUploadFiles * ImageUpload.MaxMb * 1024L * 1024 + 1024 * 1024)]
    public async Task<IActionResult> UploadImages(Guid id, List<IFormFile> files, string? attribution, CancellationToken ct)
    {
        if (files.Count == 0) Error(Messages.ImageRequired);
        else if (files.Count > MaxUploadFiles) Error($"Mỗi lần tải tối đa {MaxUploadFiles} ảnh.");
        else
        {
            var added = 0;
            var failed = new List<string>();
            foreach (var file in files)
            {
                try
                {
                    ImageUpload.Validate(file.Length, file.ContentType);
                    await using var stream = file.OpenReadStream();
                    await places.AddUploadedImageAsync(id, stream, attribution, ct);
                    added++;
                }
                catch (AppException ex)
                {
                    failed.Add($"{file.FileName}: {ex.Errors?.Values.SelectMany(v => v).FirstOrDefault() ?? ex.Message}");
                }
            }
            if (added > 0) Success($"Đã tải lên {added} ảnh (đã xóa thông tin EXIF, kể cả vị trí GPS).");
            if (failed.Count > 0) Error("Không tải được: " + string.Join("; ", failed));
        }
        return RedirectToAction(nameof(Edit), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> RemoveImage(Guid id, Guid imageId, CancellationToken ct)
    {
        await RunAsync(() => places.RemoveImageAsync(id, imageId, ct), "Đã xóa ảnh.");
        return RedirectToAction(nameof(Edit), new { id });
    }

    private IActionResult Back(string? returnUrl, Guid id) =>
        !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? Redirect(returnUrl) : RedirectToAction(nameof(Edit), new { id });

    private async Task<PlaceFormViewModel> FormAsync(PlaceEditModel form, AdminPlaceDetail? detail, CancellationToken ct) =>
        new(form, detail, await lookups.GetProvincesAsync(ct), await lookups.GetCategoriesAsync(ct, includeEmergency: true), await publicPlaces.GetTagsAsync(ct));
}
