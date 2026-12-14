using TourV.Domain.Common;

namespace TourV.Domain.Users;

/// <summary>TK04: interests (at least 3 tags) used by the place recommendation (S1).</summary>
public class UserInterest
{
    public const int Minimum = 3;

    public Guid UserId { get; set; }
    public int TagId { get; set; }
}

/// <summary>TK05: privacy settings, one row per user (created with defaults on first read).</summary>
public class UserPrivacySettings : IAuditable
{
    public Guid UserId { get; set; }
    /// <summary>Default visibility proposed when writing a post.</summary>
    public Visibility DefaultPostVisibility { get; set; } = Visibility.Public;
    /// <summary>Default visibility of a new check-in.</summary>
    public Visibility DefaultCheckInVisibility { get; set; } = Visibility.Followers;
    /// <summary>Who can see my footprint map, timeline and statistics (ST03, ST04).</summary>
    public Visibility FootprintVisibility { get; set; } = Visibility.Followers;
    /// <summary>Appear in user search (XH05).</summary>
    public bool Searchable { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>FCM registration token of a device (XH07, AT02).</summary>
public class DeviceToken : Entity
{
    public Guid UserId { get; set; }
    public string Token { get; set; } = string.Empty;
    public string Platform { get; set; } = "android";
    public DateTime LastSeenAt { get; set; }
}
