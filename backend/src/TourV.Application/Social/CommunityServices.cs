using FluentValidation;
using Microsoft.EntityFrameworkCore;
using TourV.Application.Abstractions;
using TourV.Application.Admin;
using TourV.Application.Common;
using TourV.Domain.Common;
using TourV.Domain.Social;
using TourV.Domain.Users;

namespace TourV.Application.Social;

/// <summary>XH03 comments with one level of replies.</summary>
public interface ICommentService
{
    Task<CursorPage<CommentDto>> ListAsync(Guid postId, Guid? viewer, string? cursor, int limit, CancellationToken ct);
    Task<CommentDto> CreateAsync(Guid userId, Guid postId, CreateCommentRequest request, CancellationToken ct);
    Task DeleteAsync(Guid userId, Guid commentId, CancellationToken ct);
}

public sealed class CommentService(IAppDbContext db, INotificationService notifications) : ICommentService
{
    private const int MaxReplies = 50;

    /// <summary>Top-level comments oldest first (cursor), each with its replies.</summary>
    public async Task<CursorPage<CommentDto>> ListAsync(Guid postId, Guid? viewer, string? cursor, int limit, CancellationToken ct)
    {
        limit = Math.Clamp(limit, 1, 50);
        if (!await db.Posts.VisibleTo(db, viewer).AnyAsync(p => p.Id == postId, ct)) throw AppException.NotFound(Messages.PostNotFound);

        var roots = db.Comments.AsNoTracking().Where(c => c.PostId == postId && c.ParentId == null && !c.IsHidden);
        // XH09: comments of users blocked either way are not shown
        var blocked = viewer is { } v ? PostQueries.BlockedWith(db, v) : db.UserBlocks.Where(_ => false).Select(b => b.BlockedId);
        roots = roots.Where(c => !blocked.Contains(c.AuthorId));
        if (Cursor.Decode(cursor) is { } cur)
            roots = roots.Where(c => c.CreatedAt > cur.CreatedAt || (c.CreatedAt == cur.CreatedAt && c.Id.CompareTo(cur.Id) > 0));
        var page = await roots.OrderBy(c => c.CreatedAt).ThenBy(c => c.Id).Take(limit + 1).ToListAsync(ct);
        var hasMore = page.Count > limit;
        if (hasMore) page.RemoveAt(limit);

        var rootIds = page.Select(c => c.Id).ToList();
        var replies = await db.Comments.AsNoTracking()
            .Where(c => c.ParentId != null && rootIds.Contains(c.ParentId.Value) && !c.IsHidden && !blocked.Contains(c.AuthorId))
            .OrderBy(c => c.CreatedAt).ToListAsync(ct);
        var authors = await PostQueries.UsersAsync(db, page.Concat(replies).Select(c => c.AuthorId), ct);

        CommentDto Map(Comment c, IReadOnlyList<CommentDto> children) =>
            new(c.Id, c.PostId, c.ParentId, authors.GetValueOrDefault(c.AuthorId) ?? new UserSummaryDto(c.AuthorId, User.DeletedDisplayName, null),
                c.Content, c.CreatedAt, c.AuthorId == viewer, children);

        var byParent = replies.ToLookup(r => r.ParentId!.Value);
        var items = page.Select(c => Map(c, byParent[c.Id].Take(MaxReplies).Select(r => Map(r, [])).ToList())).ToList();
        return new CursorPage<CommentDto>(items, hasMore ? new Cursor(page[^1].CreatedAt, page[^1].Id).Encode() : null);
    }

    public async Task<CommentDto> CreateAsync(Guid userId, Guid postId, CreateCommentRequest request, CancellationToken ct)
    {
        var post = await db.Posts.AsNoTracking().VisibleTo(db, userId).FirstOrDefaultAsync(p => p.Id == postId, ct)
                   ?? throw AppException.NotFound(Messages.PostNotFound);

        Comment? parent = null;
        if (request.ParentId is { } parentId)
        {
            parent = await db.Comments.AsNoTracking().FirstOrDefaultAsync(c => c.Id == parentId && c.PostId == postId, ct)
                     ?? throw AppException.NotFound(Messages.CommentNotFound);
            // A hidden comment, or one by someone who blocked you (or you blocked), cannot be answered (QT08, XH09).
            if (parent.IsHidden || await PostQueries.BlockedWith(db, userId).ContainsAsync(parent.AuthorId, ct))
                throw AppException.NotFound(Messages.CommentNotFound);
        }
        // One level only: replying to a reply attaches to its root comment.
        var rootId = parent?.ParentId ?? parent?.Id;
        var comment = new Comment { PostId = postId, AuthorId = userId, ParentId = rootId, Content = request.Content.Trim() };
        db.Comments.Add(comment);
        await db.SaveChangesAsync(ct);
        await db.Posts.Where(p => p.Id == postId).ExecuteUpdateAsync(s => s.SetProperty(p => p.CommentCount, p => p.CommentCount + 1), ct);

        var actor = await db.Users.Where(u => u.Id == userId).Select(u => u.FullName).FirstAsync(ct);
        await notifications.NotifyAsync(new NotifyCommand(post.AuthorId, NotificationType.Comment, Messages.NotifyComment(actor),
            userId, postId, comment.Id), ct);
        // Replies: the author of the comment answered and the author of the thread (root comment) are told,
        // except the post author, who already got the "comment" notification.
        if (parent is not null)
        {
            var recipients = new HashSet<Guid> { parent.AuthorId };
            if (parent.ParentId is { } rootOfParent)
                recipients.Add(await db.Comments.Where(c => c.Id == rootOfParent).Select(c => c.AuthorId).FirstAsync(ct));
            recipients.Remove(post.AuthorId);
            foreach (var recipient in recipients)
                await notifications.NotifyAsync(new NotifyCommand(recipient, NotificationType.Reply, Messages.NotifyReply(actor),
                    userId, postId, comment.Id), ct);
        }

        var author = (await PostQueries.UsersAsync(db, [userId], ct))[userId];
        return new CommentDto(comment.Id, postId, comment.ParentId, author, comment.Content, comment.CreatedAt, true, []);
    }

    /// <summary>The author of the comment or of the post can delete it (replies go with their root).</summary>
    public async Task DeleteAsync(Guid userId, Guid commentId, CancellationToken ct)
    {
        var comment = await db.Comments.FirstOrDefaultAsync(c => c.Id == commentId, ct) ?? throw AppException.NotFound(Messages.CommentNotFound);
        var postAuthor = await db.Posts.IgnoreQueryFilters().Where(p => p.Id == comment.PostId).Select(p => p.AuthorId).FirstAsync(ct);
        if (comment.AuthorId != userId && postAuthor != userId) throw AppException.Forbidden("not_owner", Messages.NotYourContent);

        // Only what is still counted: a comment hidden by an admin was already taken out of CommentCount (QT08).
        var removed = comment.IsHidden ? 0 : await CommentCounting.WeightAsync(db, comment, ct);
        comment.IsDeleted = true;
        if (comment.ParentId is null)
            await db.Comments.Where(c => c.ParentId == comment.Id).ExecuteUpdateAsync(s => s.SetProperty(c => c.IsDeleted, true), ct);
        await db.SaveChangesAsync(ct);
        await db.Posts.IgnoreQueryFilters().Where(p => p.Id == comment.PostId)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.CommentCount, p => p.CommentCount >= removed ? p.CommentCount - removed : 0), ct);
    }
}

/// <summary>XH04 profiles and one-way follows, XH05 user search.</summary>
public interface IUserService
{
    Task<UserProfileDto> GetProfileAsync(Guid userId, Guid? viewer, CancellationToken ct);
    Task<UserProfileDto> FollowAsync(Guid followerId, Guid followeeId, CancellationToken ct);
    Task<UserProfileDto> UnfollowAsync(Guid followerId, Guid followeeId, CancellationToken ct);
    Task<CursorPage<UserSummaryDto>> FollowersAsync(Guid userId, string? cursor, int limit, CancellationToken ct);
    Task<CursorPage<UserSummaryDto>> FollowingAsync(Guid userId, string? cursor, int limit, CancellationToken ct);
    Task<IReadOnlyList<UserSummaryDto>> SearchAsync(string? q, Guid? viewer, CancellationToken ct);
}

public sealed class UserService(IAppDbContext db, INotificationService notifications) : IUserService
{
    public async Task<UserProfileDto> GetProfileAsync(Guid userId, Guid? viewer, CancellationToken ct)
    {
        var u = await db.Users.AsNoTracking().FirstOrDefaultAsync(x => x.Id == userId && !x.IsDeleted, ct)
                ?? throw AppException.NotFound(Messages.UserNotFound);
        // XH09: a user who blocked me is not found; one I blocked is shown so that I can unblock
        if (viewer is { } who && await db.UserBlocks.AnyAsync(b => b.BlockerId == userId && b.BlockedId == who, ct))
            throw AppException.NotFound(Messages.UserNotFound);
        var isBlocked = viewer is { } blocker && await db.UserBlocks.AnyAsync(b => b.BlockerId == blocker && b.BlockedId == userId, ct);
        var followers = await db.Follows.CountAsync(f => f.FolloweeId == userId, ct);
        var following = await db.Follows.CountAsync(f => f.FollowerId == userId, ct);
        var posts = await db.Posts.VisibleTo(db, viewer).CountAsync(p => p.AuthorId == userId, ct);
        var isFollowing = viewer is { } me && await db.Follows.AnyAsync(f => f.FollowerId == me && f.FolloweeId == userId, ct);
        var interests = await (from i in db.UserInterests
                               join t in db.Tags on i.TagId equals t.Id
                               where i.UserId == userId
                               orderby t.DisplayOrder
                               select t.Name).ToListAsync(ct);
        var friends = await db.Friendships.CountAsync(f => f.Status == FriendshipStatus.Accepted && (f.RequesterId == userId || f.AddresseeId == userId), ct);
        var state = FriendState.None;
        if (viewer is { } v && v != userId)
        {
            var link = await db.Friendships.AsNoTracking()
                .FirstOrDefaultAsync(f => (f.RequesterId == v && f.AddresseeId == userId) || (f.RequesterId == userId && f.AddresseeId == v), ct);
            state = link is null ? FriendState.None
                : link.Status == FriendshipStatus.Accepted ? FriendState.Friends
                : link.RequesterId == v ? FriendState.RequestSent : FriendState.RequestReceived;
        }
        return new UserProfileDto(u.Id, u.FullName, u.AvatarUrl, u.Bio, followers, following, posts, isFollowing, viewer == userId, interests,
            friends, state, isBlocked);
    }

    public async Task<UserProfileDto> FollowAsync(Guid followerId, Guid followeeId, CancellationToken ct)
    {
        if (followerId == followeeId) throw AppException.BadRequest("cannot_follow_self", Messages.CannotFollowSelf);
        if (!await db.Users.AnyAsync(u => u.Id == followeeId && !u.IsDeleted, ct)) throw AppException.NotFound(Messages.UserNotFound);
        if (await PostQueries.BlockedWith(db, followerId).AnyAsync(id => id == followeeId, ct))
            throw AppException.BadRequest("blocked", Messages.UserBlockedAction);
        if (!await db.Follows.AnyAsync(f => f.FollowerId == followerId && f.FolloweeId == followeeId, ct))
        {
            db.Follows.Add(new Follow { FollowerId = followerId, FolloweeId = followeeId });
            try
            {
                await db.SaveChangesAsync(ct);
                var actor = await db.Users.Where(u => u.Id == followerId).Select(u => u.FullName).FirstAsync(ct);
                await notifications.NotifyAsync(new NotifyCommand(followeeId, NotificationType.Follow, Messages.NotifyFollow(actor),
                    followerId, TargetId: followerId), ct);
            }
            catch (DbUpdateException)
            {
                // already following (double tap)
            }
        }
        return await GetProfileAsync(followeeId, followerId, ct);
    }

    public async Task<UserProfileDto> UnfollowAsync(Guid followerId, Guid followeeId, CancellationToken ct)
    {
        await db.Follows.Where(f => f.FollowerId == followerId && f.FolloweeId == followeeId).ExecuteDeleteAsync(ct);
        return await GetProfileAsync(followeeId, followerId, ct);
    }

    public Task<CursorPage<UserSummaryDto>> FollowersAsync(Guid userId, string? cursor, int limit, CancellationToken ct) =>
        PageAsync(db.Follows.Where(f => f.FolloweeId == userId), takeFollower: true, cursor, limit, ct);

    public Task<CursorPage<UserSummaryDto>> FollowingAsync(Guid userId, string? cursor, int limit, CancellationToken ct) =>
        PageAsync(db.Follows.Where(f => f.FollowerId == userId), takeFollower: false, cursor, limit, ct);

    private async Task<CursorPage<UserSummaryDto>> PageAsync(IQueryable<Follow> follows, bool takeFollower, string? cursor, int limit,
        CancellationToken ct)
    {
        limit = Math.Clamp(limit, 1, 50);
        if (Cursor.Decode(cursor) is { } c)
            follows = takeFollower
                ? follows.Where(f => f.CreatedAt < c.CreatedAt || (f.CreatedAt == c.CreatedAt && f.FollowerId.CompareTo(c.Id) < 0))
                : follows.Where(f => f.CreatedAt < c.CreatedAt || (f.CreatedAt == c.CreatedAt && f.FolloweeId.CompareTo(c.Id) < 0));
        var ordered = takeFollower
            ? follows.OrderByDescending(f => f.CreatedAt).ThenByDescending(f => f.FollowerId)
            : follows.OrderByDescending(f => f.CreatedAt).ThenByDescending(f => f.FolloweeId);
        var page = (await ordered.Take(limit + 1).AsNoTracking().ToListAsync(ct))
            .Select(f => (UserId: takeFollower ? f.FollowerId : f.FolloweeId, f.CreatedAt)).ToList();
        var hasMore = page.Count > limit;
        if (hasMore) page.RemoveAt(limit);
        var users = await PostQueries.UsersAsync(db, page.Select(p => p.UserId), ct);
        return new CursorPage<UserSummaryDto>(page.Where(p => users.ContainsKey(p.UserId)).Select(p => users[p.UserId]).ToList(),
            hasMore ? new Cursor(page[^1].CreatedAt, page[^1].UserId).Encode() : null);
    }

    /// <summary>XH05: by name without diacritics; users who turned off "Searchable" (TK05) are not listed.</summary>
    public async Task<IReadOnlyList<UserSummaryDto>> SearchAsync(string? q, Guid? viewer, CancellationToken ct)
    {
        var key = TextNormalizer.ForSearch(q);
        if (key.Length < 2) return [];
        return await db.Users.AsNoTracking()
            .Where(u => !u.IsDeleted && u.EmailConfirmed && u.SearchName.Contains(key))
            .Where(u => !db.UserPrivacySettings.Any(p => p.UserId == u.Id && !p.Searchable))
            .Where(u => viewer == null || !db.UserBlocks.Any(b => (b.BlockerId == u.Id && b.BlockedId == viewer) || (b.BlockerId == viewer && b.BlockedId == u.Id)))
            .OrderByDescending(u => u.SearchName.StartsWith(key))
            .ThenByDescending(u => db.Follows.Count(f => f.FolloweeId == u.Id))
            .Take(20)
            .Select(u => new UserSummaryDto(u.Id, u.FullName, u.AvatarUrl))
            .ToListAsync(ct);
    }
}

/// <summary>XH06: reports go to the moderation queue (QT03).</summary>
public interface IReportService
{
    Task<ReportDto> CreateAsync(Guid reporterId, CreateReportRequest request, CancellationToken ct);
}

public sealed class ReportService(IAppDbContext db) : IReportService
{
    public async Task<ReportDto> CreateAsync(Guid reporterId, CreateReportRequest request, CancellationToken ct)
    {
        var exists = request.TargetType switch
        {
            ReportTargetType.Post => await db.Posts.VisibleTo(db, reporterId).AnyAsync(p => p.Id == request.TargetId, ct),
            ReportTargetType.Comment => await db.Comments.AnyAsync(c => c.Id == request.TargetId, ct),
            ReportTargetType.User => await db.Users.AnyAsync(u => u.Id == request.TargetId && !u.IsDeleted, ct),
            ReportTargetType.Review => await db.Reviews.AnyAsync(r => r.Id == request.TargetId, ct),
            _ => false,
        };
        if (!exists) throw AppException.NotFound(Messages.ReportTargetNotFound);
        if (await db.Reports.AnyAsync(r => r.ReporterId == reporterId && r.TargetType == request.TargetType
                                           && r.TargetId == request.TargetId && r.Status == ReportStatus.Pending, ct))
            throw AppException.Conflict("report_duplicate", Messages.ReportDuplicate);

        var report = new Report
        {
            ReporterId = reporterId, TargetType = request.TargetType, TargetId = request.TargetId, Reason = request.Reason,
            Details = string.IsNullOrWhiteSpace(request.Details) ? null : request.Details.Trim(),
        };
        db.Reports.Add(report);
        await db.SaveChangesAsync(ct);
        return new ReportDto(report.Id, report.TargetType, report.TargetId, report.Reason, report.Status, report.CreatedAt);
    }
}

internal sealed class CreateCommentRequestValidator : AbstractValidator<CreateCommentRequest>
{
    public CreateCommentRequestValidator() =>
        RuleFor(x => x.Content).NotEmpty().WithMessage(Messages.CommentRequired)
            .MaximumLength(Comment.ContentMaxLength).WithMessage(Messages.CommentTooLong(Comment.ContentMaxLength));
}

internal sealed class CreateReportRequestValidator : AbstractValidator<CreateReportRequest>
{
    public CreateReportRequestValidator()
    {
        RuleFor(x => x.TargetType).IsInEnum();
        RuleFor(x => x.Reason).IsInEnum();
        RuleFor(x => x.Details).MaximumLength(Report.DetailsMaxLength);
        RuleFor(x => x.Details).NotEmpty().When(x => x.Reason == ReportReason.Other).WithMessage(Messages.ReportDetailsRequired);
    }
}
