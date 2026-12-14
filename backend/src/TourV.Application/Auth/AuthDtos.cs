namespace TourV.Application.Auth;

/// <summary>PhoneNumber is optional (Vietnamese mobile, see VietnamPhone) and stays private.</summary>
public sealed record RegisterRequest(string FullName, string Email, string Password, string? PhoneNumber = null);
public sealed record RegisterResponse(string Email, int OtpExpiresInSeconds, int ResendAfterSeconds);

public sealed record VerifyEmailRequest(string Email, string Code);
public sealed record ResendOtpRequest(string Email);

public sealed record LoginRequest(string Email, string Password);
public sealed record RefreshRequest(string RefreshToken);
public sealed record LogoutRequest(string RefreshToken);

public sealed record UserDto(Guid Id, string Email, string FullName, string? AvatarUrl, IReadOnlyList<string> Roles);

public sealed record AuthResponse(
    string AccessToken,
    DateTime AccessTokenExpiresAt,
    string RefreshToken,
    DateTime RefreshTokenExpiresAt,
    UserDto User);

public sealed record ForgotPasswordRequest(string Email);
public sealed record ResetPasswordRequest(string Email, string Code, string NewPassword);
public sealed record GoogleLoginRequest(string IdToken);
