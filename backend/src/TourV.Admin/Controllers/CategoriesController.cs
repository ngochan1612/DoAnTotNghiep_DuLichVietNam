using Microsoft.AspNetCore.Mvc;
using TourV.Admin.Models;
using TourV.Application.Places;

namespace TourV.Admin.Controllers;

/// <summary>QT04: place categories.</summary>
public sealed class CategoriesController(IPlaceAdminService places) : AdminControllerBase
{
    public async Task<IActionResult> Index(int? edit, CancellationToken ct)
    {
        var categories = await places.ListCategoriesAsync(ct);
        var form = edit is { } id && categories.FirstOrDefault(c => c.Id == id) is { } c
            ? new CategoryEditModel { Id = c.Id, Code = c.Code, Name = c.Name, DisplayOrder = c.DisplayOrder }
            : new CategoryEditModel { DisplayOrder = (categories.Count == 0 ? 0 : categories.Max(x => x.DisplayOrder)) + 1 };
        return View(new CategoryListViewModel(categories, form));
    }

    [HttpPost]
    public async Task<IActionResult> Save(CategoryEditModel form, CancellationToken ct)
    {
        if (await TryAsync(() => places.SaveCategoryAsync(form, ct), nameof(CategoryListViewModel.Form)))
        {
            Success(form.Id is null ? "Đã thêm danh mục." : "Đã lưu danh mục.");
            return RedirectToAction(nameof(Index));
        }
        return View(nameof(Index), new CategoryListViewModel(await places.ListCategoriesAsync(ct), form));
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await RunAsync(() => places.DeleteCategoryAsync(id, ct), "Đã xóa danh mục.");
        return RedirectToAction(nameof(Index));
    }
}
