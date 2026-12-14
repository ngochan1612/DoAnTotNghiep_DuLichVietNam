using Microsoft.AspNetCore.Mvc;
using TourV.Infrastructure.Osm;

namespace TourV.Admin.Controllers;

/// <summary>QT06 (P2): download OpenStreetMap data (Overpass) and import it as places, from the admin site.</summary>
public sealed class OsmController(OsmAdminService osm) : AdminControllerBase
{
    public IActionResult Index() => View(osm.List());

    [HttpPost]
    public IActionResult Fetch(string name)
    {
        try
        {
            osm.StartFetch(name);
            Success($"Đang tải \"{name}\" từ Overpass (chạy nền, có thể mất vài phút). Tải lại trang để xem kết quả.");
        }
        catch (ArgumentException)
        {
            Error("Không tìm thấy truy vấn Overpass này.");
        }
        catch (Exception)
        {
            Error("Chưa chạy được tác vụ nền (Hangfire). Hãy kiểm tra API đang chạy.");
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public IActionResult Import(string name, int? maxPerProvince, bool enrich, bool dryRun)
    {
        try
        {
            osm.StartImport(new OsmImportRequest(name, maxPerProvince is > 0 ? maxPerProvince : null, enrich, dryRun));
            Success(dryRun
                ? $"Đang chạy thử nhập \"{name}\" (không lưu gì). Tải lại trang để xem kết quả."
                : $"Đang nhập \"{name}\" (chạy nền). Địa điểm đã có được cập nhật theo OsmId, địa điểm admin đã sửa được giữ nguyên.");
        }
        catch (ArgumentException)
        {
            Error("Chưa có file dữ liệu: hãy bấm \"Tải từ Overpass\" trước.");
        }
        catch (Exception)
        {
            Error("Chưa chạy được tác vụ nền (Hangfire). Hãy kiểm tra API đang chạy.");
        }
        return RedirectToAction(nameof(Index));
    }
}
