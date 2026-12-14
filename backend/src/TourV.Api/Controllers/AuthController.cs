using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TourV.Api.Infrastructure;
using TourV.Application.Auth;

namespace TourV.Api.Controllers;

[ApiController]
[Route("api/v1/auth")]
[AllowAnonymous]
public sealed class AuthController(IAuthService auth) : ControllerBase
{
    /// <summary>TK01: create an account and send a 6-digit code to the email.</summary>
    [HttpPost("register")]
    public Task<RegisterResponse> Register(RegisterRequest request, CancellationToken ct) => auth.RegisterAsync(request, ct);

    /// <summary>TK01: confirm the email with the code; signs the user in.</summary>
    [HttpPost("verify-email")]
    public Task<AuthResponse> VerifyEmail(VerifyEmailRequest request, CancellationToken ct) => auth.VerifyEmailAsync(request, ct);

    [HttpPost("resend-otp")]
    public Task<RegisterResponse> ResendOtp(ResendOtpRequest request, CancellationToken ct) => auth.ResendOtpAsync(request, ct);

    /// <summary>TK02: email + password login.</summary>
    [HttpPost("login")]
    public Task<AuthResponse> Login(LoginRequest request, CancellationToken ct) => auth.LoginAsync(request, ct);

    /// <summary>Exchange a refresh token for a new pair (the old refresh token stops working).</summary>
    [HttpPost("refresh")]
    public Task<AuthResponse> Refresh(RefreshRequest request, CancellationToken ct) => auth.RefreshAsync(request, ct);

    [HttpPost("logout")]
    public async Task<IActionResult> Logout(LogoutRequest request, CancellationToken ct)
    {
        await auth.LogoutAsync(request, ct);
        return NoContent();
    }
}

[ApiController]
[Route("api/v1/me")]
public sealed class MeController(IAuthService auth) : ControllerBase
{
    [HttpGet]
    public Task<UserDto> Get(CancellationToken ct) => auth.GetMeAsync(User.GetUserId(), ct);
}
