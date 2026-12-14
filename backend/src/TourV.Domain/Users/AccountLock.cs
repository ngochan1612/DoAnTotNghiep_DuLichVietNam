namespace TourV.Domain.Users;

/// <summary>
/// QT02: an admin lock uses the Identity lockout with an end date at the end of time, unlike the few-minute
/// lockout after too many wrong passwords. Both block sign-in; only the admin lock is shown as "Đã khóa".
/// </summary>
public static class AccountLock
{
    public static readonly DateTimeOffset Forever = new(9999, 12, 31, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Anything later than this is an admin lock (a password lockout lasts minutes).</summary>
    public static readonly DateTimeOffset AdminThreshold = new(9000, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public static bool IsLockedByAdmin(DateTimeOffset? lockoutEnd) => lockoutEnd >= AdminThreshold;
}
