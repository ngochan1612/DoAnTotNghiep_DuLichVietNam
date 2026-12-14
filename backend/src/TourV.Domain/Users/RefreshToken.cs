using TourV.Domain.Common;

namespace TourV.Domain.Users;

/// <summary>
/// Refresh token, stored only as a SHA-256 hash. Each refresh rotates the token:
/// the old one is revoked and points to its replacement. Presenting a revoked token
/// again means it was stolen, so every active token of that user is revoked.
/// </summary>
public class RefreshToken : Entity
{
    public Guid UserId { get; set; }
    public User? User { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public Guid? ReplacedByTokenId { get; set; }

    public bool IsActive(DateTime utcNow) => RevokedAt is null && utcNow < ExpiresAt;

    public void Revoke(DateTime utcNow, Guid? replacedBy = null)
    {
        RevokedAt ??= utcNow;
        ReplacedByTokenId ??= replacedBy;
    }
}
