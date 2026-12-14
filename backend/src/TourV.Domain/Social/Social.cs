using TourV.Domain.Common;

namespace TourV.Domain.Social;

/// <summary>XH01: a post tagged with at least one approved place, up to 10 images.</summary>
public class Post : Entity, ISoftDelete
{
    public const int ContentMaxLength = 5000;
    public const int MaxImages = 10;
    public const int MinPlaces = 1;
    public const int MaxPlaces = 10;

    public Guid AuthorId { get; set; }
    public string Content { get; set; } = string.Empty;
    public Visibility Visibility { get; set; }
    public int LikeCount { get; set; }
    public int CommentCount { get; set; }
    public int ShareCount { get; set; }
    public bool IsDeleted { get; set; }
    /// <summary>Hidden by an admin after a report (XH06, QT03).</summary>
    public bool IsHidden { get; set; }

    /// <summary>XH08: one short video (at most 60 s, uploaded through the API so its location metadata is removed).</summary>
    public string? VideoUrl { get; set; }
    public int? VideoDurationSeconds { get; set; }
    public int? VideoWidth { get; set; }
    public int? VideoHeight { get; set; }

    /// <summary>ST06: a public itinerary shared by this post (shown while it stays public).</summary>
    public Guid? ItineraryId { get; set; }

    /// <summary>
    /// Optional weather tag (chosen by the author): the weather at the first tagged place when the post was written.
    /// Taken by the server from the forecast, never typed by the user; the author can remove it later but not add it.
    /// </summary>
    public string? WeatherIcon { get; set; }
    public double? WeatherTemperature { get; set; }
    public string? WeatherDescription { get; set; }
    public const int WeatherDescriptionMaxLength = 100;

    public List<PostPlace> Places { get; set; } = [];
    public List<PostImage> Images { get; set; } = [];
    public List<PostHashtag> Hashtags { get; set; } = [];
}

public class PostPlace
{
    public Guid PostId { get; set; }
    public Guid PlaceId { get; set; }
    public int Order { get; set; }
}

public class PostImage : Entity
{
    public Guid PostId { get; set; }
    public string Url { get; set; } = string.Empty;
    public int Width { get; set; }
    public int Height { get; set; }
    public int Order { get; set; }
}

public class Hashtag : Entity
{
    /// <summary>Normalised key ("dalat") used for search; Display keeps the first spelling ("ĐàLạt").</summary>
    public string Tag { get; set; } = string.Empty;
    public string Display { get; set; } = string.Empty;
    public int PostCount { get; set; }
}

public class PostHashtag
{
    public Guid PostId { get; set; }
    public Guid HashtagId { get; set; }
    public Hashtag Hashtag { get; set; } = null!;
}

/// <summary>XH03: one reaction per user and post (the table keeps its old name, a row is any of the six reactions).</summary>
public class Like : IAuditable
{
    public Guid UserId { get; set; }
    public Guid PostId { get; set; }
    public Reaction Reaction { get; set; } = Reaction.Like;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>A post a user saved to read again later. Only that user sees it; the author is not told.</summary>
public class SavedPost : IAuditable
{
    public Guid UserId { get; set; }
    public Guid PostId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Comments have one level of replies: a reply to a reply is attached to the root comment.</summary>
public class Comment : Entity, ISoftDelete
{
    public const int ContentMaxLength = 1000;

    public Guid PostId { get; set; }
    public Guid AuthorId { get; set; }
    public Guid? ParentId { get; set; }
    public string Content { get; set; } = string.Empty;
    public bool IsDeleted { get; set; }
    public bool IsHidden { get; set; }
}

/// <summary>XH03: re-share of a post to my followers, with an optional comment.</summary>
public class Share : Entity
{
    public const int ContentMaxLength = 1000;

    public Guid UserId { get; set; }
    public Guid PostId { get; set; }
    public string? Content { get; set; }
    public Visibility Visibility { get; set; }
}

/// <summary>XH04: one-way follow (there is no two-way friendship).</summary>
public class Follow : IAuditable
{
    public Guid FollowerId { get; set; }
    public Guid FolloweeId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public enum FriendshipStatus : byte { Pending = 0, Accepted = 1 }

/// <summary>
/// XH10: two-way friendship (decided 2026-11-29). One row per pair: RequesterId asked AddresseeId. Declining, cancelling
/// and unfriending delete the row. Accepting makes both users follow each other (follows stay one-way otherwise).
/// </summary>
public class Friendship : IAuditable
{
    public Guid RequesterId { get; set; }
    public Guid AddresseeId { get; set; }
    public FriendshipStatus Status { get; set; }
    public DateTime? AcceptedAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>
/// XH09: BlockerId blocked BlockedId. Both stop seeing each other's posts and comments, cannot follow, befriend or interact;
/// the blocked user cannot find or open the blocker's profile. Follows and friendship are removed when blocking.
/// </summary>
public class UserBlock : IAuditable
{
    public Guid BlockerId { get; set; }
    public Guid BlockedId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>How the viewer relates to a profile (XH10).</summary>
public enum FriendState : byte { None = 0, Friends = 1, RequestSent = 2, RequestReceived = 3 }

public enum ReportTargetType : byte { Post = 0, Comment = 1, User = 2, Review = 3 }
public enum ReportReason : byte { Spam = 0, Inappropriate = 1, Harassment = 2, FalseInformation = 3, Scam = 4, Other = 5 }
public enum ReportStatus : byte { Pending = 0, Resolved = 1, Dismissed = 2 }

/// <summary>XH06: report of a post, comment, user or review; handled in the admin moderation queue (QT03).</summary>
public class Report : Entity
{
    public const int DetailsMaxLength = 1000;

    public Guid ReporterId { get; set; }
    public ReportTargetType TargetType { get; set; }
    public Guid TargetId { get; set; }
    public ReportReason Reason { get; set; }
    public string? Details { get; set; }
    public ReportStatus Status { get; set; }
    public Guid? HandledById { get; set; }
    public DateTime? HandledAt { get; set; }
    public string? Resolution { get; set; }
}

public enum NotificationType : byte
{
    Like = 0, Comment = 1, Reply = 2, Follow = 3, Share = 4, FriendRequest = 5, FriendAccepted = 6,
    ProposalApproved = 10, ProposalRejected = 11,
    GroupInvite = 20, GroupItinerary = 21, GroupMemberInvite = 22, GroupExpense = 23, GroupMeetup = 24, GroupPoll = 25,
    SosAlert = 30, SosAcknowledged = 31, SosResolved = 32, SafetyTimerReminder = 33, SafetyTimerOverdue = 34, SafetyTimerSafe = 35,
    SeasonStarted = 40, SeasonPeak = 41,
    System = 99,
}

/// <summary>XH07: in-app notification (also pushed through SignalR and FCM).</summary>
public class Notification : Entity
{
    public Guid UserId { get; set; }
    public NotificationType Type { get; set; }
    public Guid? ActorId { get; set; }
    public Guid? PostId { get; set; }
    public Guid? CommentId { get; set; }
    public Guid? TargetId { get; set; }
    public string Text { get; set; } = string.Empty;
    public bool IsRead { get; set; }
    public DateTime? ReadAt { get; set; }
}
