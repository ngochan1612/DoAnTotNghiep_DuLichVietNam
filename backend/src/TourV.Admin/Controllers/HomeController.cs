using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TourV.Admin.Models;
using TourV.Application.Admin;

namespace TourV.Admin.Controllers;

/// <summary>QT01: dashboard (aggregates only; SOS locations are never shown to admins).</summary>
public sealed class HomeController(IAdminDashboardService dashboard) : Controller
{
    public async Task<IActionResult> Index(int days = 30, CancellationToken ct = default) => View(await dashboard.GetAsync(days, ct));

    [AllowAnonymous]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error() =>
        View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
}
