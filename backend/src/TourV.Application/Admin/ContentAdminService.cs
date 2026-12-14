using Microsoft.EntityFrameworkCore;
using TourV.Application.Abstractions;
using TourV.Application.Common;
using TourV.Application.Places;
using TourV.Application.Social;
using TourV.Domain.Common;
using TourV.Domain.Social;
using TourV.Domain.Users;

namespace TourV.Application.Admin;

public enum ContentFilter { All = 0, Reported = 1, Hidden = 2 }

public sealed record AdminContentQuery
{
    /// <summary>Text of the content, or the author's name.</summary>
    public string? Q { get; init; }
    public ContentFilter Filter { get; init; }
    public Guid? AuthorId { get; init; }
    public int Page { get; init; } = 1;
    public int Size { get; init; } = 20;
}

public sealed record AdminPostRow(
    Guid Id, Guid AuthorId, string AuthorName, string Content, Visibility Visibility, bool IsHidden, IReadOnlyList<string> Places,
    int Images, int Likes, int Comments, int PendingReports, DateTime CreatedAt);

public sealed record AdminCommentRow(
    Guid Id, Guid PostId, Guid AuthorId, string AuthorName, string Content, bool IsReply, bool IsHidden, string PostPreview,
    int PendingReports, DateTime CreatedAt);

public sealed record AdminReviewRow(
    Guid Id, Guid PlaceId, string PlaceName, Guid UserId, string AuthorName, int Rating, string? Content, int PendingReports,
    DateTime CreatedAt);

/// <summary>
/// QT08 (decided 2026-12-04): admin lists of posts, comments and reviews with search, so content can be handled
/// without waiting for a report. Private posts ("Chỉ mình tôi") and their comments are never listed. Hiding a post or
/// comment (or removing a review) tells the author and closes the pending reports about it; showing it again tells
/// the author too.
/// </summary>
public interface IContentAdminService
{
    Task<PagedResult<AdminPostRow>> PostsAsync(AdminContentQuery query, CancellationToken ct);
    Task<PagedResult<AdminCommentRow>> CommentsAsync(AdminContentQuery query, CancellationToken ct);
    /// <summary>Reviews are removed, not hidden: <see cref="ContentFilter.Hidden"/> lists nothing.</summary>
    Task<PagedResult<AdminReviewRow>> ReviewsAsync(AdminContentQuery query, CancellationToken ct);
    Task SetPostHiddenAsync(Guid adminId, Guid postId, bool hidden, CancellationToken ct);
    Task SetCommentHiddenAsync(Guid adminId, Guid commentId, bool hidden, CancellationToken ct);
    Task RemoveReviewAsync(Guid adminId, Guid reviewId, CancellationToken ct);
}

public sealed class ContentAdminService(IAppDbContext db, INotificationService notifications, IReviewService reviews, TimeProvider clock,
    TourV.Application.Places.IPlaceCoverService covers)
    : IContentAdminService
{
    private const int PreviewLength = 300;

    private static string Cut(string? text) =>
        string.IsNullOrEmpty(text) ? "" : text.Length <= PreviewLength ? text : text[..PreviewLength].TrimEnd() + "…";

    private static (int Page, int Size) Paging(AdminContentQuery q) => (Math.Max(1, q.Page), Math.Clamp(q.Size, 5, 100));

    private IQueryable<Guid> AuthorsMatching(string text)
    {
        var normalized = TextNormalizer.ForSearch(text);
        return db.Users.Where(u => !u.IsDeleted && u.SearchName.Contains(normalized)).Select(u => u.Id);
    }

    public async Task<PagedResult<AdminPostRow>> PostsAsync(AdminContentQuery query, CancellationToken ct)
    {
        var (page, size) = Paging(query);
        var q = db.Posts.AsNoTracking().Where(p => p.Visibility != Visibility.Private);
        if (query.AuthorId is { } author) q = q.Where(p => p.AuthorId == author);
        q = query.Filter switch
        {
            ContentFilter.Hidden => q.Where(p => p.IsHidden),
            ContentFilter.Reported => q.Where(p => db.Reports.Any(r => r.Status == ReportStatus.Pending && r.TargetType == ReportTargetType.Post && r.TargetId == p.Id)),
            _ => q,
        };
        if (!string.IsNullOrWhiteSpace(query.Q))
        {
            var text = query.Q.Trim();
            var authors = AuthorsMatching(text);
            q = q.Where(p => p.Content.Contains(text) || authors.Contains(p.AuthorId));
        }

        var total = await q.CountAsync(ct);
        var rows = await q.OrderByDescending(p => p.CreatedAt).ThenBy(p => p.Id).Skip((page - 1) * size).Take(size)
            .Select(p => new
            {
                p.Id, p.AuthorId, p.Content, p.Visibility, p.IsHidden, p.LikeCount, p.CommentCount, p.CreatedAt,
                Author = db.Users.Where(u => u.Id == p.AuthorId).Select(u => u.IsDeleted ? User.DeletedDisplayName : u.FullName).FirstOrDefault(),
                Places = (from pp in db.PostPlaces
                          join place in db.Places.IgnoreQueryFilters() on pp.PlaceId equals place.Id
                          where pp.PostId == p.Id
                          orderby pp.Order
                          select place.Name).ToList(),
                Images = db.PostImages.Count(i => i.PostId == p.Id),
                Reports = db.Reports.Count(r => r.Status == ReportStatus.Pending && r.TargetType == ReportTargetType.Post && r.TargetId == p.Id),
            })
            .ToListAsync(ct);
        var items = rows.Select(r => new AdminPostRow(r.Id, r.AuthorId, r.Author ?? User.DeletedDisplayName, Cut(r.Content), r.Visibility,
            r.IsHidden, r.Places, r.Images, r.LikeCount, r.CommentCount, r.Reports, r.CreatedAt)).ToList();
        return new PagedResult<AdminPostRow>(items, page, size, total);
    }

    public async Task<PagedResult<AdminCommentRow>> CommentsAsync(AdminContentQuery query, CancellationToken ct)
    {
        var (page, size) = Paging(query);
        var q = from c in db.Comments.AsNoTracking()
                join p in db.Posts on c.PostId equals p.Id
                where p.Visibility != Visibility.Private
                select c;
        if (query.AuthorId is { } author) q = q.Where(c => c.AuthorId == author);
        q = query.Filter switch
        {
            ContentFilter.Hidden => q.Where(c => c.IsHidden),
            ContentFilter.Reported => q.Where(c => db.Reports.Any(r => r.Status == ReportStatus.Pending && r.TargetType == ReportTargetType.Comment && r.TargetId == c.Id)),
            _ => q,
        };
        if (!string.IsNullOrWhiteSpace(query.Q))
        {
            var text = query.Q.Trim();
            var authors = AuthorsMatching(text);
            q = q.Where(c => c.Content.Contains(text) || authors.Contains(c.AuthorId));
        }

        var total = await q.CountAsync(ct);
        var rows = await q.OrderByDescending(c => c.CreatedAt).ThenBy(c => c.Id).Skip((page - 1) * size).Take(size)
            .Select(c => new
            {
                c.Id, c.PostId, c.AuthorId, c.Content, c.ParentId, c.IsHidden, c.CreatedAt,
                Author = db.Users.Where(u => u.Id == c.AuthorId).Select(u => u.IsDeleted ? User.DeletedDisplayName : u.FullName).FirstOrDefault(),
                Post = db.Posts.Where(p => p.Id == c.PostId).Select(p => p.Content).FirstOrDefault(),
                Reports = db.Reports.Count(r => r.Status == ReportStatus.Pending && r.TargetType == ReportTargetType.Comment && r.TargetId == c.Id),
            })
            .ToListAsync(ct);
        var items = rows.Select(r => new AdminCommentRow(r.Id, r.PostId, r.AuthorId, r.Author ?? User.DeletedDisplayName, Cut(r.Content),
            r.ParentId is not null, r.IsHidden, Cut(r.Post), r.Reports, r.CreatedAt)).ToList();
        return new PagedResult<AdminCommentRow>(items, page, size, total);
    }

    public async Task<PagedResult<AdminReviewRow>> ReviewsAsync(AdminContentQuery query, CancellationToken ct)
    {
        var (page, size) = Paging(query);
        if (query.Filter == ContentFilter.Hidden) return new PagedResult<AdminReviewRow>([], page, size, 0);
        var q = db.Reviews.AsNoTracking();
        if (query.AuthorId is { } author) q = q.Where(r => r.UserId == author);
        if (query.Filter == ContentFilter.Reported) q = q.Where(r => db.Reports.Any(x => x.Status == ReportStatus.Pending && x.TargetType == ReportTargetType.Review && x.TargetId == r.Id));
        if (!string.IsNullOrWhiteSpace(query.Q))
        {
            var text = query.Q.Trim();
            var authors = AuthorsMatching(text);
            var normalized = TextNormalizer.ForSearch(text);
            q = q.Where(r => (r.Content != null && r.Content.Contains(text)) || authors.Contains(r.UserId) || r.Place.SearchName.Contains(normalized));
        }

        var total = await q.CountAsync(ct);
        var rows = await q.OrderByDescending(r => r.UpdatedAt).ThenBy(r => r.Id).Skip((page - 1) * size).Take(size)
            .Select(r => new
            {
                r.Id, r.PlaceId, PlaceName = r.Place.Name, r.UserId, r.Rating, r.Content, r.CreatedAt,
                Author = db.Users.Where(u => u.Id == r.UserId).Select(u => u.IsDeleted ? User.DeletedDisplayName : u.FullName).FirstOrDefault(),
                Reports = db.Reports.Count(x => x.Status == ReportStatus.Pending && x.TargetType == ReportTargetType.Review && x.TargetId == r.Id),
            })
            .ToListAsync(ct);
        var items = rows.Select(r => new AdminReviewRow(r.Id, r.PlaceId, r.PlaceName, r.UserId, r.Author ?? User.DeletedDisplayName, r.Rating,
            r.Content is null ? null : Cut(r.Content), r.Reports, r.CreatedAt)).ToList();
        return new PagedResult<AdminReviewRow>(items, page, size, total);
    }

    public async Task SetPostHiddenAsync(Guid adminId, Guid postId, bool hidden, CancellationToken ct)
    {
        var post = await db.Posts.FirstOrDefaultAsync(p => p.Id == postId && p.Visibility != Visibility.Private, ct)
                   ?? throw AppException.NotFound(Messages.PostNotFound);
        if (post.IsHidden == hidden) return;
        post.IsHidden = hidden;
        if (hidden) await CloseReportsAsync(adminId, ReportTargetType.Post, postId, ct);
        await db.SaveChangesAsync(ct);
        await covers.RefreshForPostAsync(postId, ct); // its photo stops (or starts again) being a place cover
        await notifications.NotifyAsync(new NotifyCommand(post.AuthorId, NotificationType.System,
            hidden ? Messages.ContentHiddenPost : Messages.ContentRestoredPost, PostId: post.Id), ct);
    }

    public async Task SetCommentHiddenAsync(Guid adminId, Guid commentId, bool hidden, CancellationToken ct)
    {
        var comment = await (from c in db.Comments
                             join p in db.Posts on c.PostId equals p.Id
                             where c.Id == commentId && p.Visibility != Visibility.Private
                             select c).FirstOrDefaultAsync(ct)
                      ?? throw AppException.NotFound(Messages.CommentNotFound);
        if (comment.IsHidden == hidden) return;

        comment.IsHidden = hidden;
        var weight = await CommentCounting.WeightAsync(db, comment, ct);
        var delta = hidden ? -weight : weight;
        if (delta != 0)
            await db.Posts.IgnoreQueryFilters().Where(p => p.Id == comment.PostId)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.CommentCount, p => p.CommentCount + delta >= 0 ? p.CommentCount + delta : 0), ct);
        if (hidden) await CloseReportsAsync(adminId, ReportTargetType.Comment, commentId, ct);
        await db.SaveChangesAsync(ct);
        await notifications.NotifyAsync(new NotifyCommand(comment.AuthorId, NotificationType.System,
            hidden ? Messages.ContentHiddenComment : Messages.ContentRestoredComment, PostId: comment.PostId, CommentId: comment.Id), ct);
    }

    public async Task RemoveReviewAsync(Guid adminId, Guid reviewId, CancellationToken ct)
    {
        var review = await db.Reviews.FirstOrDefaultAsync(r => r.Id == reviewId, ct) ?? throw AppException.NotFound(Messages.AdminReviewNotFound);
        db.Reviews.Remove(review);
        await CloseReportsAsync(adminId, ReportTargetType.Review, reviewId, ct);
        await db.SaveChangesAsync(ct);
        await reviews.RecomputeAsync(review.PlaceId, ct);
        await notifications.NotifyAsync(new NotifyCommand(review.UserId, NotificationType.System, Messages.ContentHiddenReview,
            TargetId: review.PlaceId), ct);
    }

    /// <summary>Pending reports about content the admin just hid are done (saved with the caller's SaveChanges).</summary>
    private async Task CloseReportsAsync(Guid adminId, ReportTargetType type, Guid id, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        foreach (var r in await db.Reports.Where(r => r.Status == ReportStatus.Pending && r.TargetType == type && r.TargetId == id).ToListAsync(ct))
        {
            r.Status = ReportStatus.Resolved;
            r.HandledById = adminId;
            r.HandledAt = now;
            r.Resolution = Messages.ReportResolvedDefault;
        }
    }
}

/// <summary>How many comments of a post's CommentCount one comment stands for while it is shown.</summary>
public static class CommentCounting
{
    /// <summary>
    /// A top-level comment counts with its shown replies (hiding it hides them too); a reply counts 1 when its parent is
    /// shown, else 0. Uses the state of the parent and replies, not the comment's own IsHidden.
    /// </summary>
    public static async Task<int> WeightAsync(IAppDbContext db, Comment comment, CancellationToken ct) =>
        comment.ParentId is null
            ? 1 + await db.Comments.CountAsync(c => c.ParentId == comment.Id && !c.IsHidden, ct)
            : await db.Comments.AnyAsync(c => c.Id == comment.ParentId && !c.IsHidden, ct) ? 1 : 0;
}
