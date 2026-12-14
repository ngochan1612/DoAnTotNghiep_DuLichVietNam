using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using TourV.Application.Common;

namespace TourV.Admin.Controllers;

/// <summary>Shared helpers: flash messages and turning AppException into form errors.</summary>
public abstract class AdminControllerBase : Controller
{
    protected void Success(string message) => TempData["Success"] = message;
    protected void Error(string message) => TempData["Error"] = message;

    /// <summary>Id of the signed-in admin (Identity cookie: NameIdentifier = user id).</summary>
    protected Guid CurrentUserId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    /// <summary>Back to the list the admin came from (local URLs only), otherwise to the given action.</summary>
    protected IActionResult BackTo(string? returnUrl, string fallbackAction, object? routeValues = null) =>
        !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? Redirect(returnUrl) : RedirectToAction(fallbackAction, routeValues);

    /// <summary>Runs a service call; on AppException copies field errors into ModelState and returns false.</summary>
    protected async Task<bool> TryAsync(Func<Task> action, string? fieldPrefix = null)
    {
        // A field that failed to bind (e.g. "10,7769" for a coordinate) arrives as 0/null: never save it.
        if (!ModelState.IsValid)
        {
            ModelState.AddModelError(string.Empty, "Có trường nhập sai định dạng (số thập phân dùng dấu chấm, ví dụ 10.7769). Vui lòng kiểm tra lại.");
            return false;
        }
        try
        {
            await action();
            return true;
        }
        catch (AppException ex)
        {
            if (ex.Errors is { Count: > 0 })
            {
                foreach (var (field, messages) in ex.Errors)
                    foreach (var m in messages)
                        ModelState.AddModelError(fieldPrefix is null ? field : $"{fieldPrefix}.{Pascal(field)}", m);
            }
            else
            {
                ModelState.AddModelError(string.Empty, ex.Message);
            }
            return false;
        }
    }

    /// <summary>Runs an action and shows its error as a flash message (for buttons outside forms).</summary>
    protected async Task RunAsync(Func<Task> action, string successMessage)
    {
        try
        {
            await action();
            Success(successMessage);
        }
        catch (AppException ex)
        {
            Error(ex.Errors?.Values.SelectMany(v => v).FirstOrDefault() ?? ex.Message);
        }
    }

    private static string Pascal(string name) => string.IsNullOrEmpty(name) ? name : char.ToUpperInvariant(name[0]) + name[1..];
}
