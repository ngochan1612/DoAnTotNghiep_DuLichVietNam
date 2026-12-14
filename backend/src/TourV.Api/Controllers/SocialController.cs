using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TourV.Api.Infrastructure;
using TourV.Application.Common;
using TourV.Application.Social;
using TourV.Domain.Social;

namespace TourV.Api.Controllers;

/// <summary>XH01 posts, XH02 feed, XH03 reactions, comments, shares, saved posts. Guests can read public posts.</summary>
[ApiController]
[Route("api/v1")]
public sealed class PostsController(IPostService posts, ICommentService comments) : ControllerBase
{
    /// <summary>XH02: mode=following (default for signed-in users) or explore (recent public posts).</summary>
    [HttpGet("feed")]
    [AllowAnonymous]
    public Task<CursorPage<FeedItemDto>> Feed([FromQuery] FeedMode mode = FeedMode.Following, [FromQuery] string? cursor = null,
        [FromQuery] int limit = 20, CancellationToken ct = default) =>
        posts.FeedAsync(User.GetUserIdOrNull(), mode, cursor, limit, ct);

    [HttpPost("posts")]
    public async Task<ActionResult<PostDto>> Create(CreatePostRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await posts.CreateAsync(User.GetUserId(), request, ct));

    [HttpGet("posts/{id:guid}")]
    [AllowAnonymous]
    public Task<PostDto> Get(Guid id, CancellationToken ct) => posts.GetAsync(id, User.GetUserIdOrNull(), ct);

    [HttpPut("posts/{id:guid}")]
    public Task<PostDto> Update(Guid id, UpdatePostRequest request, CancellationToken ct) => posts.UpdateAsync(User.GetUserId(), id, request, ct);

    [HttpDelete("posts/{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await posts.DeleteAsync(User.GetUserId(), id, ct);
        return NoContent();
    }

    /// <summary>XH03: react to a post. Without <paramref name="reaction"/> it is a like; another reaction replaces the current one.</summary>
    [HttpPut("posts/{id:guid}/like")]
    public Task<PostDto> Like(Guid id, CancellationToken ct, [FromQuery] Reaction reaction = Reaction.Like) =>
        posts.LikeAsync(User.GetUserId(), id, reaction, ct);

    [HttpDelete("posts/{id:guid}/like")]
    public Task<PostDto> Unlike(Guid id, CancellationToken ct) => posts.UnlikeAsync(User.GetUserId(), id, ct);

    /// <summary>Save a post to read again later (only the user sees the list).</summary>
    [HttpPut("posts/{id:guid}/save")]
    public Task<PostDto> Save(Guid id, CancellationToken ct) => posts.SaveAsync(User.GetUserId(), id, ct);

    [HttpDelete("posts/{id:guid}/save")]
    public async Task<IActionResult> Unsave(Guid id, CancellationToken ct)
    {
        await posts.UnsaveAsync(User.GetUserId(), id, ct);
        return NoContent();
    }

    [HttpGet("me/saved-posts")]
    public Task<CursorPage<PostDto>> SavedPosts([FromQuery] string? cursor = null, [FromQuery] int limit = 20, CancellationToken ct = default) =>
        posts.SavedAsync(User.GetUserId(), cursor, limit, ct);

    [HttpPost("posts/{id:guid}/share")]
    public Task<PostDto> Share(Guid id, ShareRequest request, CancellationToken ct) => posts.ShareAsync(User.GetUserId(), id, request, ct);

    [HttpDelete("shares/{id:guid}")]
    public async Task<IActionResult> DeleteShare(Guid id, CancellationToken ct)
    {
        await posts.DeleteShareAsync(User.GetUserId(), id, ct);
        return NoContent();
    }

    [HttpGet("posts/{id:guid}/comments")]
    [AllowAnonymous]
    public Task<CursorPage<CommentDto>> Comments(Guid id, [FromQuery] string? cursor, [FromQuery] int limit = 20, CancellationToken ct = default) =>
        comments.ListAsync(id, User.GetUserIdOrNull(), cursor, limit, ct);

    [HttpPost("posts/{id:guid}/comments")]
    public async Task<ActionResult<CommentDto>> Comment(Guid id, CreateCommentRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await comments.CreateAsync(User.GetUserId(), id, request, ct));

    [HttpDelete("comments/{id:guid}")]
    public async Task<IActionResult> DeleteComment(Guid id, CancellationToken ct)
    {
        await comments.DeleteAsync(User.GetUserId(), id, ct);
        return NoContent();
    }

    /// <summary>DD03: posts tagged with a place.</summary>
    [HttpGet("places/{id:guid}/posts")]
    [AllowAnonymous]
    public Task<CursorPage<PostDto>> PlacePosts(Guid id, [FromQuery] string? cursor, [FromQuery] int limit = 10, CancellationToken ct = default) =>
        posts.ByPlaceAsync(id, User.GetUserIdOrNull(), cursor, limit, ct);

    /// <summary>XH05: hashtag search and posts of a hashtag.</summary>
    [HttpGet("hashtags")]
    [AllowAnonymous]
    public Task<IReadOnlyList<HashtagDto>> Hashtags([FromQuery] string? q, CancellationToken ct) => posts.SearchHashtagsAsync(q, ct);

    [HttpGet("hashtags/{tag}/posts")]
    [AllowAnonymous]
    public Task<CursorPage<PostDto>> HashtagPosts(string tag, [FromQuery] string? cursor, [FromQuery] int limit = 20, CancellationToken ct = default) =>
        posts.ByHashtagAsync(tag, User.GetUserIdOrNull(), cursor, limit, ct);
}

/// <summary>XH04 profiles and follows, XH05 user search.</summary>
[ApiController]
[Route("api/v1/users")]
public sealed class UsersController(IUserService users, IPostService posts, IFriendService friends, IBlockService blocks) : ControllerBase
{
    [HttpGet]
    [AllowAnonymous]
    public Task<IReadOnlyList<UserSummaryDto>> Search([FromQuery] string? q, CancellationToken ct) => users.SearchAsync(q, User.GetUserIdOrNull(), ct);

    [HttpGet("{id:guid}")]
    [AllowAnonymous]
    public Task<UserProfileDto> Profile(Guid id, CancellationToken ct) => users.GetProfileAsync(id, User.GetUserIdOrNull(), ct);

    [HttpGet("{id:guid}/posts")]
    [AllowAnonymous]
    public Task<CursorPage<PostDto>> Posts(Guid id, [FromQuery] string? cursor, [FromQuery] int limit = 20, CancellationToken ct = default) =>
        posts.ByUserAsync(id, User.GetUserIdOrNull(), cursor, limit, ct);

    /// <summary>Profile tab "Bài đăng lại": posts this user shared, each by the share's own visibility.</summary>
    [HttpGet("{id:guid}/shares")]
    [AllowAnonymous]
    public Task<CursorPage<FeedItemDto>> Shares(Guid id, [FromQuery] string? cursor, [FromQuery] int limit = 20, CancellationToken ct = default) =>
        posts.SharesByUserAsync(id, User.GetUserIdOrNull(), cursor, limit, ct);

    [HttpPut("{id:guid}/follow")]
    public Task<UserProfileDto> Follow(Guid id, CancellationToken ct) => users.FollowAsync(User.GetUserId(), id, ct);

    [HttpDelete("{id:guid}/follow")]
    public Task<UserProfileDto> Unfollow(Guid id, CancellationToken ct) => users.UnfollowAsync(User.GetUserId(), id, ct);

    /// <summary>XH10: send a friend request, or accept the one this user sent you.</summary>
    [HttpPut("{id:guid}/friend")]
    public Task<UserProfileDto> AddFriend(Guid id, CancellationToken ct) => friends.AddAsync(User.GetUserId(), id, ct);

    /// <summary>XH10: cancel your request, decline theirs, or unfriend.</summary>
    [HttpDelete("{id:guid}/friend")]
    public Task<UserProfileDto> RemoveFriend(Guid id, CancellationToken ct) => friends.RemoveAsync(User.GetUserId(), id, ct);

    /// <summary>XH09: block (also removes follows and friendship both ways) / unblock.</summary>
    [HttpPut("{id:guid}/block")]
    public Task<UserProfileDto> Block(Guid id, CancellationToken ct) => blocks.BlockAsync(User.GetUserId(), id, ct);

    [HttpDelete("{id:guid}/block")]
    public Task<UserProfileDto> Unblock(Guid id, CancellationToken ct) => blocks.UnblockAsync(User.GetUserId(), id, ct);

    [HttpGet("{id:guid}/friends")]
    [AllowAnonymous]
    public Task<IReadOnlyList<UserSummaryDto>> Friends(Guid id, CancellationToken ct) => friends.FriendsAsync(id, ct);

    [HttpGet("{id:guid}/followers")]
    [AllowAnonymous]
    public Task<CursorPage<UserSummaryDto>> Followers(Guid id, [FromQuery] string? cursor, [FromQuery] int limit = 30, CancellationToken ct = default) =>
        users.FollowersAsync(id, cursor, limit, ct);

    [HttpGet("{id:guid}/following")]
    [AllowAnonymous]
    public Task<CursorPage<UserSummaryDto>> Following(Guid id, [FromQuery] string? cursor, [FromQuery] int limit = 30, CancellationToken ct = default) =>
        users.FollowingAsync(id, cursor, limit, ct);
}

/// <summary>XH06 reports and XH07 notifications.</summary>
[ApiController]
[Route("api/v1")]
public sealed class EngagementController(IReportService reports, INotificationService notifications, IFriendService friends,
    IBlockService blocks) : ControllerBase
{
    /// <summary>XH09: users I blocked.</summary>
    [HttpGet("me/blocks")]
    public Task<IReadOnlyList<UserSummaryDto>> Blocks(CancellationToken ct) => blocks.ListAsync(User.GetUserId(), ct);

    /// <summary>XH10: friend requests received (to accept or decline) and sent (to cancel).</summary>
    [HttpGet("me/friend-requests")]
    public Task<FriendRequestsDto> FriendRequests(CancellationToken ct) => friends.RequestsAsync(User.GetUserId(), ct);

    [HttpPost("reports")]
    public async Task<ActionResult<ReportDto>> Report(CreateReportRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await reports.CreateAsync(User.GetUserId(), request, ct));

    [HttpGet("notifications")]
    public Task<CursorPage<NotificationDto>> Notifications([FromQuery] string? cursor, [FromQuery] int limit = 20, CancellationToken ct = default) =>
        notifications.ListAsync(User.GetUserId(), cursor, limit, ct);

    [HttpGet("notifications/unread-count")]
    public async Task<object> UnreadCount(CancellationToken ct) => new { count = await notifications.UnreadCountAsync(User.GetUserId(), ct) };

    [HttpPost("notifications/read")]
    public async Task<IActionResult> MarkRead(MarkReadRequest request, CancellationToken ct)
    {
        await notifications.MarkReadAsync(User.GetUserId(), request, ct);
        return NoContent();
    }
}
