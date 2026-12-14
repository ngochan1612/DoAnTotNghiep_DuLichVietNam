using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using TourV.Admin.Models;
using TourV.Domain.Users;

namespace TourV.Admin.Controllers;

[AllowAnonymous]
public sealed class AccountController(SignInManager<User> signIn, UserManager<User> users) : Controller
{
    [HttpGet]
    public IActionResult Login(string? returnUrl = null) => View(new LoginViewModel { ReturnUrl = returnUrl });

    [HttpPost]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var user = await users.FindByEmailAsync(model.Email.Trim());
        if (user is null)
            return Fail(model, "Email hoặc mật khẩu không đúng.");

        var check = await signIn.CheckPasswordSignInAsync(user, model.Password, lockoutOnFailure: true);
        if (check.IsLockedOut)
            return Fail(model, "Tài khoản tạm thời bị khóa do đăng nhập sai nhiều lần. Vui lòng thử lại sau ít phút.");
        if (!check.Succeeded)
            return Fail(model, "Email hoặc mật khẩu không đúng.");
        if (!await users.IsInRoleAsync(user, Roles.Admin))
            return Fail(model, "Tài khoản này không có quyền quản trị.");

        await signIn.SignInAsync(user, isPersistent: model.RememberMe);
        return LocalRedirect(Url.IsLocalUrl(model.ReturnUrl) ? model.ReturnUrl! : "/");
    }

    [HttpPost]
    public async Task<IActionResult> Logout()
    {
        await signIn.SignOutAsync();
        return RedirectToAction(nameof(Login));
    }

    private ViewResult Fail(LoginViewModel model, string message)
    {
        ModelState.AddModelError(string.Empty, message);
        model.Password = string.Empty;
        return View(model);
    }
}
