using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TourV.Application.Abstractions;
using TourV.Application.Common;
using TourV.Domain.Users;

namespace TourV.Application.Auth;

public interface IAuthService
{
    Task<RegisterResponse> RegisterAsync(RegisterRequest request, CancellationToken ct);
    Task<AuthResponse> VerifyEmailAsync(VerifyEmailRequest request, CancellationToken ct);
    Task<RegisterResponse> ResendOtpAsync(ResendOtpRequest request, CancellationToken ct);
    Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken ct);
    Task<AuthResponse> RefreshAsync(RefreshRequest request, CancellationToken ct);
    Task LogoutAsync(LogoutRequest request, CancellationToken ct);
    Task<UserDto> GetMeAsync(Guid userId, CancellationToken ct);
    Task<RegisterResponse> ForgotPasswordAsync(ForgotPasswordRequest request, CancellationToken ct);
    Task ResetPasswordAsync(ResetPasswordRequest request, CancellationToken ct);
    Task<AuthResponse> GoogleLoginAsync(GoogleLoginRequest request, CancellationToken ct);
}

/// <summary>TK01 sign-up with email OTP, TK02 email login, JWT access token + rotating refresh token.</summary>
public sealed class AuthService : IAuthService
{
    private readonly UserManager<User> _users;
    private readonly IAppDbContext _db;
    private readonly IJwtTokenService _jwt;
    private readonly IEmailSender _email;
    private readonly TimeProvider _clock;
    private readonly JwtOptions _jwtOptions;

    private readonly IGoogleTokenValidator _google;

    public AuthService(UserManager<User> users, IAppDbContext db, IJwtTokenService jwt, IEmailSender email,
        TimeProvider clock, IOptions<JwtOptions> jwtOptions, IGoogleTokenValidator google)
    {
        _users = users;
        _db = db;
        _jwt = jwt;
        _email = email;
        _clock = clock;
        _jwtOptions = jwtOptions.Value;
        _google = google;
    }

    /// <summary>A lock by an admin (QT02) is permanent; otherwise it is the short lockout after wrong passwords.</summary>
    private static AppException LockedError(User user) => AccountLock.IsLockedByAdmin(user.LockoutEnd)
        ? AppException.Forbidden("account_disabled", Messages.AccountDisabled)
        : AppException.TooManyRequests("account_locked", Messages.AccountLocked);

    /// <summary>TK03: sends a reset code. Same answer whether the email exists or not (no account enumeration).</summary>
    public async Task<RegisterResponse> ForgotPasswordAsync(ForgotPasswordRequest request, CancellationToken ct)
    {
        var email = request.Email.Trim();
        var user = await _users.FindByEmailAsync(email);
        if (user is { EmailConfirmed: true, IsDeleted: false } && !AccountLock.IsLockedByAdmin(user.LockoutEnd))
            await SendOtpAsync(user, OtpPurpose.ResetPassword, failIfCoolingDown: true, ct);
        return OtpSentResponse(email);
    }

    /// <summary>TK03: checks the code, sets the new password and ends every session.</summary>
    public async Task ResetPasswordAsync(ResetPasswordRequest request, CancellationToken ct)
    {
        var user = await _users.FindByEmailAsync(request.Email.Trim());
        if (user is null || user.IsDeleted) throw AppException.BadRequest("otp_invalid", Messages.OtpInvalid);
        if (AccountLock.IsLockedByAdmin(user.LockoutEnd)) throw LockedError(user);

        var otp = await _db.EmailOtps
            .Where(o => o.UserId == user.Id && o.Purpose == OtpPurpose.ResetPassword)
            .OrderByDescending(o => o.CreatedAt)
            .FirstOrDefaultAsync(ct)
            ?? throw AppException.BadRequest("otp_invalid", Messages.OtpInvalid);
        var result = otp.Check(SecretHasher.HashOtp(user.Id, request.Code.Trim()), Now);
        await _db.SaveChangesAsync(ct);
        switch (result)
        {
            case OtpCheckResult.Valid: break;
            case OtpCheckResult.Expired: throw AppException.BadRequest("otp_expired", Messages.OtpExpired);
            case OtpCheckResult.TooManyAttempts: throw AppException.BadRequest("otp_too_many_attempts", Messages.OtpTooManyAttempts);
            default: throw AppException.BadRequest("otp_invalid", Messages.OtpInvalid);
        }

        var token = await _users.GeneratePasswordResetTokenAsync(user);
        var reset = await _users.ResetPasswordAsync(user, token, request.NewPassword);
        if (!reset.Succeeded)
            throw AppException.Validation(new Dictionary<string, string[]> { ["newPassword"] = [Messages.PasswordRule] });
        await _users.ResetAccessFailedCountAsync(user);
        if (!AccountLock.IsLockedByAdmin(user.LockoutEnd))
            await _users.SetLockoutEndDateAsync(user, null);
        await RevokeAllSessionsAsync(_db, user.Id, Now, ct);
    }

    /// <summary>TK02: Google sign-in. The app sends the Google ID token; the account is created on first use.</summary>
    public async Task<AuthResponse> GoogleLoginAsync(GoogleLoginRequest request, CancellationToken ct)
    {
        if (!_google.IsConfigured) throw new AppException(503, "google_not_configured", Messages.GoogleNotConfigured);
        var identity = await _google.ValidateAsync(request.IdToken, ct);
        if (identity is null || !identity.EmailVerified)
            throw AppException.Unauthorized("google_token_invalid", Messages.GoogleTokenInvalid);

        const string provider = "Google";
        var user = await _users.FindByLoginAsync(provider, identity.Subject)
                   ?? await _users.FindByEmailAsync(identity.Email);
        if (user is null)
        {
            user = new User
            {
                UserName = identity.Email, Email = identity.Email, EmailConfirmed = true,
                FullName = string.IsNullOrWhiteSpace(identity.Name) ? identity.Email.Split('@')[0] : identity.Name.Trim(),
            };
            var created = await _users.CreateAsync(user);
            if (!created.Succeeded) throw AppException.BadRequest("register_failed", Messages.RegisterFailed);
            await _users.AddToRoleAsync(user, Roles.User);
        }
        else
        {
            if (user.IsDeleted) throw AppException.Unauthorized("session_expired", Messages.SessionExpired);
            if (await _users.IsLockedOutAsync(user))
                throw LockedError(user);
            if (!user.EmailConfirmed)
            {
                // Pre-hijack protection: discard any unverified password, phone, or OTP set before Google confirmed ownership.
                if (await _users.HasPasswordAsync(user))
                    await _users.RemovePasswordAsync(user);
                var pendingOtps = await _db.EmailOtps.Where(o => o.UserId == user.Id).ToListAsync(ct);
                if (pendingOtps.Count > 0)
                {
                    _db.EmailOtps.RemoveRange(pendingOtps);
                    await _db.SaveChangesAsync(ct);
                }
                user.EmailConfirmed = true;
                user.PhoneNumber = null;
                if (!string.IsNullOrWhiteSpace(identity.Name))
                    user.FullName = identity.Name.Trim();
                await _users.UpdateAsync(user);
                await _users.UpdateSecurityStampAsync(user);
            }
        }
        if ((await _users.GetLoginsAsync(user)).All(l => l.LoginProvider != provider))
            await _users.AddLoginAsync(user, new UserLoginInfo(provider, identity.Subject, provider));
        if (await _users.IsLockedOutAsync(user))
            throw LockedError(user);

        return await IssueTokensAsync(user, ct);
    }

    /// <summary>Revokes every refresh token of the user (password change/reset).</summary>
    public static async Task RevokeAllSessionsAsync(IAppDbContext db, Guid userId, DateTime now, CancellationToken ct)
    {
        var active = await db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null).ToListAsync(ct);
        foreach (var t in active) t.Revoke(now);
        await db.SaveChangesAsync(ct);
    }

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    public async Task<RegisterResponse> RegisterAsync(RegisterRequest request, CancellationToken ct)
    {
        var email = request.Email.Trim();
        var existing = await _users.FindByEmailAsync(email);
        if (existing is not null)
        {
            if (existing.EmailConfirmed) throw AppException.Conflict("email_taken", Messages.EmailTaken);
            // Not confirmed yet: just send a new code, never overwrite the existing account.
            await SendOtpAsync(existing, OtpPurpose.ConfirmEmail, failIfCoolingDown: false, ct);
            return OtpSentResponse(existing.Email!);
        }

        var user = new User
        {
            UserName = email, Email = email, FullName = request.FullName.Trim(), PhoneNumber = VietnamPhone.Normalize(request.PhoneNumber),
        };
        var created = await _users.CreateAsync(user, request.Password);
        if (!created.Succeeded)
        {
            if (created.Errors.Any(e => e.Code is "DuplicateEmail" or "DuplicateUserName"))
                throw AppException.Conflict("email_taken", Messages.EmailTaken);
            throw AppException.BadRequest("register_failed", Messages.RegisterFailed);
        }
        await _users.AddToRoleAsync(user, Roles.User);

        await SendOtpAsync(user, OtpPurpose.ConfirmEmail, failIfCoolingDown: false, ct);
        return OtpSentResponse(email);
    }

    public async Task<RegisterResponse> ResendOtpAsync(ResendOtpRequest request, CancellationToken ct)
    {
        var user = await _users.FindByEmailAsync(request.Email.Trim());
        // Same answer for unknown or already confirmed emails, so the endpoint cannot be used to probe accounts.
        if (user is not null && !user.EmailConfirmed && !user.IsDeleted)
            await SendOtpAsync(user, OtpPurpose.ConfirmEmail, failIfCoolingDown: true, ct);
        return OtpSentResponse(request.Email.Trim());
    }

    public async Task<AuthResponse> VerifyEmailAsync(VerifyEmailRequest request, CancellationToken ct)
    {
        var user = await _users.FindByEmailAsync(request.Email.Trim());
        if (user is null || user.IsDeleted || user.EmailConfirmed)
            throw AppException.BadRequest("otp_invalid", Messages.OtpInvalid);

        var otp = await _db.EmailOtps
            .Where(o => o.UserId == user.Id && o.Purpose == OtpPurpose.ConfirmEmail)
            .OrderByDescending(o => o.CreatedAt)
            .FirstOrDefaultAsync(ct)
            ?? throw AppException.BadRequest("otp_invalid", Messages.OtpInvalid);

        var result = otp.Check(SecretHasher.HashOtp(user.Id, request.Code.Trim()), Now);
        await _db.SaveChangesAsync(ct);
        switch (result)
        {
            case OtpCheckResult.Valid: break;
            case OtpCheckResult.Expired: throw AppException.BadRequest("otp_expired", Messages.OtpExpired);
            case OtpCheckResult.TooManyAttempts: throw AppException.BadRequest("otp_too_many_attempts", Messages.OtpTooManyAttempts);
            default: throw AppException.BadRequest("otp_invalid", Messages.OtpInvalid);
        }

        if (await _users.IsLockedOutAsync(user))
            throw LockedError(user);

        user.EmailConfirmed = true;
        await _users.UpdateAsync(user);

        return await IssueTokensAsync(user, ct);
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        var user = await _users.FindByEmailAsync(request.Email.Trim())
                   ?? throw AppException.Unauthorized("invalid_credentials", Messages.InvalidCredentials);

        if (user.IsDeleted)
            throw AppException.Unauthorized("invalid_credentials", Messages.InvalidCredentials);

        if (await _users.IsLockedOutAsync(user))
            throw LockedError(user);

        if (!await _users.CheckPasswordAsync(user, request.Password))
        {
            await _users.AccessFailedAsync(user);
            if (await _users.IsLockedOutAsync(user))
                throw LockedError(user);
            throw AppException.Unauthorized("invalid_credentials", Messages.InvalidCredentials);
        }
        await _users.ResetAccessFailedCountAsync(user);

        if (!user.EmailConfirmed)
            throw AppException.Forbidden("email_not_confirmed", Messages.EmailNotConfirmed);

        return await IssueTokensAsync(user, ct);
    }

    public async Task<AuthResponse> RefreshAsync(RefreshRequest request, CancellationToken ct)
    {
        var hash = SecretHasher.Sha256(request.RefreshToken);
        var token = await _db.RefreshTokens.Include(t => t.User).FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (token?.User is null) throw AppException.Unauthorized("session_expired", Messages.SessionExpired);

        var now = Now;
        if (token.RevokedAt is not null)
        {
            // Reuse of a rotated token: assume it leaked and end every session of this user.
            var active = await _db.RefreshTokens.Where(t => t.UserId == token.UserId && t.RevokedAt == null).ToListAsync(ct);
            foreach (var t in active) t.Revoke(now);
            await _db.SaveChangesAsync(ct);
            throw AppException.Unauthorized("session_expired", Messages.SessionExpired);
        }
        if (!token.IsActive(now)) throw AppException.Unauthorized("session_expired", Messages.SessionExpired);
        if (token.User.IsDeleted) throw AppException.Unauthorized("session_expired", Messages.SessionExpired);
        if (AccountLock.IsLockedByAdmin(token.User.LockoutEnd)) throw LockedError(token.User);

        var response = await IssueTokensAsync(token.User, ct, rotated: token);
        return response;
    }

    public async Task LogoutAsync(LogoutRequest request, CancellationToken ct)
    {
        var hash = SecretHasher.Sha256(request.RefreshToken);
        var token = await _db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (token is null || token.RevokedAt is not null) return;
        token.Revoke(Now);
        await _db.SaveChangesAsync(ct);
    }

    public async Task<UserDto> GetMeAsync(Guid userId, CancellationToken ct)
    {
        var user = await _users.FindByIdAsync(userId.ToString());
        if (user is null || user.IsDeleted) throw AppException.Unauthorized("session_expired", Messages.SessionExpired);
        return ToDto(user, (await _users.GetRolesAsync(user)).ToList());
    }

    private async Task<AuthResponse> IssueTokensAsync(User user, CancellationToken ct, RefreshToken? rotated = null)
    {
        var now = Now;
        var roles = (await _users.GetRolesAsync(user)).ToList();
        var (access, accessExpires) = _jwt.CreateAccessToken(user, roles);

        var raw = SecretHasher.NewToken();
        var refresh = new RefreshToken
        {
            UserId = user.Id,
            TokenHash = SecretHasher.Sha256(raw),
            ExpiresAt = now.AddDays(_jwtOptions.RefreshTokenDays),
        };
        _db.RefreshTokens.Add(refresh);
        rotated?.Revoke(now, refresh.Id);
        await _db.SaveChangesAsync(ct);

        return new AuthResponse(access, accessExpires, raw, refresh.ExpiresAt, ToDto(user, roles));
    }

    private async Task SendOtpAsync(User user, OtpPurpose purpose, bool failIfCoolingDown, CancellationToken ct)
    {
        var now = Now;
        var previous = await _db.EmailOtps.Where(o => o.UserId == user.Id && o.Purpose == purpose).ToListAsync(ct);
        var latest = previous.MaxBy(o => o.CreatedAt);
        if (latest is not null && !latest.CanResend(now))
        {
            if (!failIfCoolingDown) return; // a code was sent moments ago, it is still valid
            var wait = (int)Math.Ceiling((EmailOtp.ResendCooldown - (now - latest.CreatedAt)).TotalSeconds);
            throw AppException.TooManyRequests("otp_cooldown", Messages.OtpResendWait(Math.Max(1, wait)));
        }

        _db.EmailOtps.RemoveRange(previous); // only the newest code is valid
        var code = SecretHasher.NewOtpCode();
        var otp = EmailOtp.Create(user.Id, purpose, SecretHasher.HashOtp(user.Id, code), now);
        _db.EmailOtps.Add(otp);
        await _db.SaveChangesAsync(ct);

        var minutes = (int)EmailOtp.Lifetime.TotalMinutes;
        var (subject, body) = purpose == OtpPurpose.ResetPassword
            ? (Messages.PasswordResetSubject, Messages.PasswordResetBody(user.FullName, code, minutes))
            : (Messages.OtpEmailSubject, Messages.OtpEmailBody(user.FullName, code, minutes));
        try
        {
            await _email.SendAsync(user.Email!, subject, body, ct);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            // The mail server failed (the sender logs why). Drop the unsent code so the resend cooldown
            // does not block an immediate retry, and tell the user to try again.
            _db.EmailOtps.Remove(otp);
            await _db.SaveChangesAsync(CancellationToken.None);
            throw AppException.ServiceUnavailable("email_send_failed", Messages.EmailSendFailed);
        }
    }

    private static RegisterResponse OtpSentResponse(string email) =>
        new(email, (int)EmailOtp.Lifetime.TotalSeconds, (int)EmailOtp.ResendCooldown.TotalSeconds);

    private static UserDto ToDto(User user, IReadOnlyList<string> roles) =>
        new(user.Id, user.Email!, user.FullName, user.AvatarUrl, roles);
}
