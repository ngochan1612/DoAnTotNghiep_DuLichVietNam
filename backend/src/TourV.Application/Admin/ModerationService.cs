using Microsoft.EntityFrameworkCore;
using TourV.Application.Abstractions;
using TourV.Application.Common;
using TourV.Application.Places;
using TourV.Application.Social;
using TourV.Domain.Common;
using TourV.Domain.Prices;
using TourV.Domain.Social;

namespace TourV.Application.Admin;

/// <summary>All pending reports about one post, comment, review or user, shown as one row of the queue.</summary>
public sealed record ReportedTarget(
    ReportTargetType Type,
    Guid TargetId,
    int ReportCount,
    IReadOnlyDictionary<ReportReason, int> Reasons,
    IReadOnlyList<string> Details,
    DateTime FirstReportedAt,
    DateTime LastReportedAt,
    Guid? AuthorId,
    string? AuthorName,
    string? Preview,
    string? Context,
    bool AlreadyHidden,
    bool Missing);

public enum ModerationAction { Hide = 0, Dismiss = 1 }

public sealed record PriceQueueRow(
    Guid Id, Guid PlaceId, string PlaceName, PriceItemType ItemType, string ItemName, long Price, DateOnly PaidAt, double? Median,
    string? FlagReason, string? ReceiptImageUrl, double? DistanceMeters, string ReporterName, DateTime CreatedAt, bool Simulated = false);

/// <summary>QT03: moderation queue for violation reports (XH06) and flagged price reports (PR).</summary>
public interface IModerationService
{
    Task<PagedResult<ReportedTarget>> ReportsAsync(int page, int size, CancellationToken ct);
    /// <summary>Hide: hides the post/comment, removes the review or locks the user; then closes every pending report on it.</summary>
    Task ResolveAsync(Guid adminId, ReportTargetType type, Guid targetId, ModerationAction action, string? note, CancellationToken ct);
    Task<PagedResult<PriceQueueRow>> PricesAsync(int page, int size, CancellationToken ct);
    Task ModeratePriceAsync(Guid id, bool approve, string? note, CancellationToken ct);
}

public sealed class ModerationService(
    IAppDbContext db,
    INotificationService notifications,
    IReviewService reviews,
    IUserAdminService userAdmin,
    TimeProvider clock,
    TourV.Application.Places.IPlaceCoverService covers) : IModerationService
{
    private const int PreviewLength = 300;

    private static string? Cut(string? text) =>
        text is null ? null : text.Length <= PreviewLength ? text : text[..PreviewLength].TrimEnd() + "…";

    public async Task<PagedResult<ReportedTarget>> ReportsAsync(int page, int size, CancellationToken ct)
    {
        page = Math.Max(1, page);
        size = Math.Clamp(size, 5, 50);
        var groups = db.Reports.AsNoTracking().Where(r => r.Status == ReportStatus.Pending)
            .GroupBy(r => new { r.TargetType, r.TargetId })
            .Select(g => new { g.Key.TargetType, g.Key.TargetId, Count = g.Count(), First = g.Min(r => r.CreatedAt), Last = g.Max(r => r.CreatedAt) });
        var total = await groups.CountAsync(ct);
        // Most reported first, then the oldest.
        var rows = await groups.OrderByDescending(g => g.Count).ThenBy(g => g.First).Skip((page - 1) * size).Take(size).ToListAsync(ct);

        var ids = rows.Select(r => r.TargetId).Distinct().ToList();
        var reports = await db.Reports.AsNoTracking().Where(r => r.Status == ReportStatus.Pending && ids.Contains(r.TargetId))
            .Select(r => new { r.TargetType, r.TargetId, r.Reason, r.Details }).ToListAsync(ct);

        var posts = await db.Posts.AsNoTracking().IgnoreQueryFilters().Where(p => ids.Contains(p.Id))
            .Select(p => new { p.Id, p.AuthorId, p.Content, p.IsHidden, p.IsDeleted }).ToDictionaryAsync(p => p.Id, ct);
        var comments = await db.Comments.AsNoTracking().IgnoreQueryFilters().Where(c => ids.Contains(c.Id))
            .Select(c => new { c.Id, c.AuthorId, c.Content, c.IsHidden, c.IsDeleted, Post = db.Posts.IgnoreQueryFilters().Where(p => p.Id == c.PostId).Select(p => p.Content).FirstOrDefault() })
            .ToDictionaryAsync(c => c.Id, ct);
        var reviewRows = await db.Reviews.AsNoTracking().IgnoreQueryFilters().Where(r => ids.Contains(r.Id))
            .Select(r => new { r.Id, r.UserId, r.Content, r.Rating, Place = db.Places.IgnoreQueryFilters().Where(p => p.Id == r.PlaceId).Select(p => p.Name).FirstOrDefault() })
            .ToDictionaryAsync(r => r.Id, ct);
        var authorIds = posts.Values.Select(p => p.AuthorId).Concat(comments.Values.Select(c => c.AuthorId))
            .Concat(reviewRows.Values.Select(r => r.UserId)).Concat(rows.Where(r => r.TargetType == ReportTargetType.User).Select(r => r.TargetId))
            .Distinct().ToList();
        var people = await db.Users.AsNoTracking().Where(u => authorIds.Contains(u.Id))
            .Select(u => new { u.Id, u.FullName, u.Bio, u.IsDeleted }).ToDictionaryAsync(u => u.Id, ct);
        string? NameOf(Guid id) => people.TryGetValue(id, out var u) ? (u.IsDeleted ? Domain.Users.User.DeletedDisplayName : u.FullName) : null;

        var items = rows.Select(r =>
        {
            var mine = reports.Where(x => x.TargetType == r.TargetType && x.TargetId == r.TargetId).ToList();
            var reasons = mine.GroupBy(x => x.Reason).ToDictionary(g => g.Key, g => g.Count());
            var details = mine.Select(x => x.Details).Where(d => !string.IsNullOrWhiteSpace(d)).Select(d => d!).Take(5).ToList();
            Guid? author = null;
            string? preview = null, context = null;
            bool hidden = false, missing = false;
            switch (r.TargetType)
            {
                case ReportTargetType.Post when posts.TryGetValue(r.TargetId, out var p):
                    (author, preview, hidden, missing) = (p.AuthorId, Cut(p.Content), p.IsHidden, p.IsDeleted);
                    break;
                case ReportTargetType.Comment when comments.TryGetValue(r.TargetId, out var c):
                    (author, preview, context, hidden, missing) = (c.AuthorId, Cut(c.Content), Cut(c.Post), c.IsHidden, c.IsDeleted);
                    break;
                case ReportTargetType.Review when reviewRows.TryGetValue(r.TargetId, out var v):
                    (author, preview, context) = (v.UserId, $"{v.Rating}★ {Cut(v.Content)}", v.Place);
                    break;
                case ReportTargetType.User when people.TryGetValue(r.TargetId, out var u):
                    (author, preview, missing) = (u.Id, Cut(u.Bio), u.IsDeleted);
                    break;
                default:
                    missing = true;
                    break;
            }
            return new ReportedTarget(r.TargetType, r.TargetId, r.Count, reasons, details, r.First, r.Last, author,
                author is { } a ? NameOf(a) : null, preview, context, hidden, missing);
        }).ToList();
        return new PagedResult<ReportedTarget>(items, page, size, total);
    }

    public async Task ResolveAsync(Guid adminId, ReportTargetType type, Guid targetId, ModerationAction action, string? note, CancellationToken ct)
    {
        var pending = await db.Reports.Where(r => r.Status == ReportStatus.Pending && r.TargetType == type && r.TargetId == targetId).ToListAsync(ct);
        if (pending.Count == 0) throw AppException.NotFound(Messages.NoPendingReports);

        NotifyCommand? notify = null;
        if (action == ModerationAction.Hide)
            notify = await HideAsync(adminId, type, targetId, ct);

        var now = clock.GetUtcNow().UtcDateTime;
        var resolution = string.IsNullOrWhiteSpace(note)
            ? (action == ModerationAction.Hide ? Messages.ReportResolvedDefault : Messages.ReportDismissedDefault)
            : note.Trim();
        foreach (var r in pending)
        {
            r.Status = action == ModerationAction.Hide ? ReportStatus.Resolved : ReportStatus.Dismissed;
            r.HandledById = adminId;
            r.HandledAt = now;
            r.Resolution = resolution.Length > 500 ? resolution[..500] : resolution;
        }
        await db.SaveChangesAsync(ct);
        // A hidden post's photo is no longer a place cover.
        if (action == ModerationAction.Hide && type == ReportTargetType.Post) await covers.RefreshForPostAsync(targetId, ct);
        if (notify is not null) await notifications.NotifyAsync(notify, ct);
    }

    /// <summary>Applies the hide action and returns the notification for the author (none for a locked user).</summary>
    private async Task<NotifyCommand?> HideAsync(Guid adminId, ReportTargetType type, Guid targetId, CancellationToken ct)
    {
        switch (type)
        {
            case ReportTargetType.Post:
            {
                var post = await db.Posts.IgnoreQueryFilters().FirstOrDefaultAsync(p => p.Id == targetId, ct);
                if (post is null || post.IsDeleted || post.IsHidden) return null;
                post.IsHidden = true;
                return new NotifyCommand(post.AuthorId, NotificationType.System, Messages.ContentHiddenPost, PostId: post.Id);
            }
            case ReportTargetType.Comment:
            {
                var comment = await db.Comments.IgnoreQueryFilters().FirstOrDefaultAsync(c => c.Id == targetId, ct);
                if (comment is null || comment.IsDeleted || comment.IsHidden) return null;
                comment.IsHidden = true;
                // Replies of a hidden top-level comment are not shown either.
                var removed = await CommentCounting.WeightAsync(db, comment, ct);
                await db.Posts.IgnoreQueryFilters().Where(p => p.Id == comment.PostId)
                    .ExecuteUpdateAsync(s => s.SetProperty(p => p.CommentCount, p => p.CommentCount >= removed ? p.CommentCount - removed : 0), ct);
                return new NotifyCommand(comment.AuthorId, NotificationType.System, Messages.ContentHiddenComment, PostId: comment.PostId,
                    CommentId: comment.Id);
            }
            case ReportTargetType.Review:
            {
                var review = await db.Reviews.FirstOrDefaultAsync(r => r.Id == targetId, ct);
                if (review is null) return null;
                db.Reviews.Remove(review); // reviews are not soft-deleted (only posts, comments and places are)
                await db.SaveChangesAsync(ct);
                await reviews.RecomputeAsync(review.PlaceId, ct);
                return new NotifyCommand(review.UserId, NotificationType.System, Messages.ContentHiddenReview, TargetId: review.PlaceId);
            }
            case ReportTargetType.User:
                await userAdmin.LockAsync(adminId, targetId, ct);
                return null;
            default:
                return null;
        }
    }

    public async Task<PagedResult<PriceQueueRow>> PricesAsync(int page, int size, CancellationToken ct)
    {
        page = Math.Max(1, page);
        size = Math.Clamp(size, 5, 50);
        var q = db.PriceReports.AsNoTracking().Where(r => r.Status == PriceReportStatus.Pending);
        var total = await q.CountAsync(ct);
        var rows = await q.OrderBy(r => r.CreatedAt).Skip((page - 1) * size).Take(size)
            .Select(r => new
            {
                r.Id, r.PlaceId, r.ItemType, r.ItemName, r.Price, r.PaidAt, r.FlagReason, r.ReceiptImageUrl, r.DistanceMeters, r.CreatedAt,
                Simulated = db.Users.Any(u => u.Id == r.UserId && u.Email != null && u.Email.EndsWith(TourV.Application.Places.CommunityPrices.DemoSuffix)),
                PlaceName = db.Places.IgnoreQueryFilters().Where(p => p.Id == r.PlaceId).Select(p => p.Name).FirstOrDefault(),
                Reporter = db.Users.Where(u => u.Id == r.UserId).Select(u => u.IsDeleted ? null : u.FullName).FirstOrDefault(),
            })
            .ToListAsync(ct);

        // Current median of the same place and item type, to compare with.
        var placeIds = rows.Select(r => r.PlaceId).Distinct().ToList();
        var since = PriceRules.WindowStart(VietnamTime.Today(clock));
        var approved = await TourV.Application.Places.CommunityPrices.Reports(db)
            .Where(r => placeIds.Contains(r.PlaceId) && r.Status == PriceReportStatus.Approved && r.PaidAt >= since)
            .Select(r => new { r.PlaceId, r.ItemType, r.Price }).ToListAsync(ct);
        var medians = approved.GroupBy(r => (r.PlaceId, r.ItemType))
            .ToDictionary(g => g.Key, g => PriceStatistics.Compute(g.Select(x => x.Price).ToList())?.Median);

        var items = rows.Select(r => new PriceQueueRow(r.Id, r.PlaceId, r.PlaceName ?? "?", r.ItemType, r.ItemName, r.Price, r.PaidAt,
            medians.GetValueOrDefault((r.PlaceId, r.ItemType)), r.FlagReason, r.ReceiptImageUrl, r.DistanceMeters,
            r.Reporter ?? Domain.Users.User.DeletedDisplayName, r.CreatedAt, r.Simulated)).ToList();
        return new PagedResult<PriceQueueRow>(items, page, size, total);
    }

    public async Task ModeratePriceAsync(Guid id, bool approve, string? note, CancellationToken ct)
    {
        var report = await db.PriceReports.FirstOrDefaultAsync(r => r.Id == id, ct) ?? throw AppException.NotFound(Messages.PriceReportNotFound);
        if (report.Status != PriceReportStatus.Pending) throw AppException.Conflict("price_moderated", Messages.PriceAlreadyModerated);
        report.Status = approve ? PriceReportStatus.Approved : PriceReportStatus.Rejected;
        report.ModerationNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim()[..Math.Min(note.Trim().Length, 500)];
        report.ModeratedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
    }
}
