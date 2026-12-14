using System.Security.Cryptography;
using System.Text;

namespace TourV.Application.Common;

/// <summary>Helpers for secrets that are stored only as hashes (refresh tokens, OTP codes).</summary>
public static class SecretHasher
{
    public static string Sha256(string value)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    /// <summary>Random URL-safe token, 64 bytes of entropy.</summary>
    public static string NewToken()
        => Convert.ToBase64String(RandomNumberGenerator.GetBytes(64))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>Random 6-digit code, 000000-999999.</summary>
    public static string NewOtpCode() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");

    /// <summary>OTP hash is bound to the user so the same code for two users hashes differently.</summary>
    public static string HashOtp(Guid userId, string code) => Sha256($"{userId:N}:{code}");
}
