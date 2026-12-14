using TourV.Domain.Common;

namespace TourV.Domain.Users;

public enum OtpPurpose
{
    ConfirmEmail = 1,
    ResetPassword = 2,
}

public enum OtpCheckResult
{
    Valid,
    Invalid,
    Expired,
    TooManyAttempts,
    AlreadyUsed,
}

/// <summary>
/// One-time code sent by email (TK01 sign-up, TK03 password reset).
/// Rules: 6 digits, valid for <see cref="Lifetime"/>, at most <see cref="MaxAttempts"/> wrong tries,
/// a new code can be requested only after <see cref="ResendCooldown"/>.
/// The code itself is never stored, only its hash.
/// </summary>
public class EmailOtp : Entity
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan ResendCooldown = TimeSpan.FromSeconds(60);
    public const int MaxAttempts = 5;

    public Guid UserId { get; set; }
    public OtpPurpose Purpose { get; set; }
    public string CodeHash { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public int FailedAttempts { get; set; }
    public DateTime? ConsumedAt { get; set; }

    public static EmailOtp Create(Guid userId, OtpPurpose purpose, string codeHash, DateTime utcNow) => new()
    {
        UserId = userId,
        Purpose = purpose,
        CodeHash = codeHash,
        CreatedAt = utcNow,
        ExpiresAt = utcNow + Lifetime,
    };

    public bool CanResend(DateTime utcNow) => utcNow - CreatedAt >= ResendCooldown;

    /// <summary>Checks a code hash and records the attempt. Consumes the OTP when it is valid.</summary>
    public OtpCheckResult Check(string codeHash, DateTime utcNow)
    {
        if (ConsumedAt is not null) return OtpCheckResult.AlreadyUsed;
        if (FailedAttempts >= MaxAttempts) return OtpCheckResult.TooManyAttempts;
        if (utcNow >= ExpiresAt) return OtpCheckResult.Expired;

        if (!string.Equals(CodeHash, codeHash, StringComparison.Ordinal))
        {
            FailedAttempts++;
            return FailedAttempts >= MaxAttempts ? OtpCheckResult.TooManyAttempts : OtpCheckResult.Invalid;
        }

        ConsumedAt = utcNow;
        return OtpCheckResult.Valid;
    }
}
