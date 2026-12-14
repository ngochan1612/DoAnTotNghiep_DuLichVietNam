using TourV.Domain.Common;
using TourV.Domain.Social;

namespace TourV.Application.Social;

public sealed record UserSummaryDto(Guid Id, string FullName, string? AvatarUrl);

public sealed record PostPlaceDto(Guid Id, string Name, string? ProvinceName);

public sealed record PostImageDto(string Url, int Width, int Height);

public sealed record PostDto(
    Guid Id,
    UserSummaryDto Author,
    string Content,
    Visibility Visibility,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    IReadOnlyList<PostPlaceDto> Places,
    IReadOnlyList<PostImageDto> Images,
    IReadOnlyList<string> Hashtags,
    int LikeCount,
    int CommentCount,
    int ShareCount,
    bool LikedByMe,
    bool IsMine,
    PostVideoDto? Video = null,
    PostItineraryDto? Itinerary = null,
    Reaction? MyReaction = null,
    IReadOnlyList<Reaction>? TopReactions = null,
    bool SavedByMe = false,
    PostWeatherDto? Weather = null);

/// <summary>Weather tag of a post: OpenWeather icon code, temperature (°C) and description at posting time.</summary>
public sealed record PostWeatherDto(string Icon, double Temperature, string Description);

/// <summary>ST06: the public itinerary shared by a post.</summary>
public sealed record PostItineraryDto(Guid Id, string Title, DateOnly StartDate, int DayCount, int PlaceCount);

/// <summary>XH08: the post's video (Width/Height as displayed, 0 when unknown).</summary>
public sealed record PostVideoDto(string Url, int DurationSeconds, int Width, int Height);

public sealed record SharedByDto(Guid ShareId, UserSummaryDto User, string? Content, DateTime SharedAt);

/// <summary>An item of the feed: a post, possibly shown because someone I follow shared it.</summary>
public sealed record FeedItemDto(string Key, PostDto Post, SharedByDto? SharedBy);

public sealed record CreatePostRequest(
    string? Content,
    IReadOnlyList<Guid> PlaceIds,
    IReadOnlyList<PostImageDto>? Images,
    Visibility? Visibility,
    PostVideoDto? Video = null,
    Guid? ItineraryId = null,
    bool AddWeather = false);

/// <summary>Edits the text and audience. <paramref name="KeepWeather"/> false removes the weather tag (it cannot be added back).</summary>
public sealed record UpdatePostRequest(string? Content, Visibility Visibility, bool KeepWeather = true);

public sealed record CommentDto(
    Guid Id, Guid PostId, Guid? ParentId, UserSummaryDto Author, string Content, DateTime CreatedAt, bool IsMine,
    IReadOnlyList<CommentDto> Replies);

public sealed record CreateCommentRequest(string Content, Guid? ParentId);

public sealed record ShareRequest(string? Content, Visibility? Visibility);

public sealed record UserProfileDto(
    Guid Id, string FullName, string? AvatarUrl, string? Bio, int FollowerCount, int FollowingCount, int PostCount,
    bool IsFollowing, bool IsMe, IReadOnlyList<string> Interests, int FriendCount = 0, FriendState Friend = FriendState.None, bool IsBlocked = false);

/// <summary>XH10: a pending friend request (Since: when it was sent).</summary>
public sealed record FriendRequestDto(UserSummaryDto User, DateTime Since);

public sealed record FriendRequestsDto(IReadOnlyList<FriendRequestDto> Incoming, IReadOnlyList<FriendRequestDto> Outgoing);

public sealed record HashtagDto(string Tag, string Display, int PostCount);

public sealed record CreateReportRequest(ReportTargetType TargetType, Guid TargetId, ReportReason Reason, string? Details);

public sealed record ReportDto(Guid Id, ReportTargetType TargetType, Guid TargetId, ReportReason Reason, ReportStatus Status, DateTime CreatedAt);

public sealed record NotificationDto(
    Guid Id, NotificationType Type, string Text, UserSummaryDto? Actor, Guid? PostId, Guid? CommentId, Guid? TargetId,
    bool IsRead, DateTime CreatedAt);

public sealed record MarkReadRequest(IReadOnlyList<Guid>? Ids);

public enum FeedMode { Following = 0, Explore = 1 }
