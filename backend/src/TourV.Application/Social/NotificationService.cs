using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TourV.Application.Abstractions;
using TourV.Application.Common;
using TourV.Domain.Social;
using TourV.Domain.Users;

namespace TourV.Application.Social;

public sealed record NotifyCommand(
    Guid RecipientId, NotificationType Type, string Text, Guid? ActorId = null, Guid? PostId = null,
    Guid? CommentId = null, Guid? TargetId = null, bool Push = true);

/// <summary>XH07: stores the notification, sends it live (SignalR) and as a push notification (FCM).</summary>
public interface INotificationService
{
    Task NotifyAsync(NotifyCommand command, CancellationToken ct);
    Task<CursorPage<NotificationDto>> ListAsync(Guid userId, string? cursor, int limit, CancellationToken ct);
    Task<int> UnreadCountAsync(Guid userId, CancellationToken ct);
    Task MarkReadAsync(Guid userId, MarkReadRequest request, CancellationToken ct);
}

public sealed class NotificationService(
    IAppDbContext db, IRealtimeNotifier realtime, IPushSender push, TimeProvider clock, ILogger<NotificationService> logger)
    : INotificationService
{
    public async Task NotifyAsync(NotifyCommand c, CancellationToken ct)
    {
        if (c.ActorId == c.RecipientId) return; // no notification for my own actions
        // XH09: nothing from someone the recipient blocked
        if (c.ActorId is { } blockedActor && await db.UserBlocks.AnyAsync(b => b.BlockerId == c.RecipientId && b.BlockedId == blockedActor, ct)) return;
        // ...nor to someone the actor blocked (both sides stop seeing each other); safety alerts (SOS, safety timer) still go out.
        var safety = c.Type is >= NotificationType.SosAlert and <= NotificationType.SafetyTimerSafe;
        if (!safety && c.ActorId is { } sender && await db.UserBlocks.AnyAsync(b => b.BlockerId == sender && b.BlockedId == c.RecipientId, ct)) return;
        var n = new Notification
        {
            UserId = c.RecipientId, Type = c.Type, Text = c.Text, ActorId = c.ActorId,
            PostId = c.PostId, CommentId = c.CommentId, TargetId = c.TargetId,
        };
        db.Notifications.Add(n);
        await db.SaveChangesAsync(ct);

        User? actor = c.ActorId is { } a ? await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == a, ct) : null;
        var payload = new NotificationPayload(n.Id, n.Type, n.Text, n.ActorId, actor is null ? null : PostQueries.Summary(actor).FullName,
            actor?.AvatarUrl, n.PostId, n.CommentId, n.TargetId, n.CreatedAt);

        // Delivery is best effort: the notification is already saved and listed in the app.
        try
        {
            await realtime.NotifyAsync(c.RecipientId, payload, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Realtime notification failed");
        }

        if (!c.Push) return;
        var tokens = await db.DeviceTokens.AsNoTracking().Where(d => d.UserId == c.RecipientId).Select(d => d.Token).ToListAsync(ct);
        if (tokens.Count == 0) return;
        try
        {
            var data = new Dictionary<string, string>
            {
                ["notificationId"] = n.Id.ToString(),
                ["type"] = n.Type.ToString(),
                ["postId"] = n.PostId?.ToString() ?? string.Empty,
                ["targetId"] = n.TargetId?.ToString() ?? string.Empty,
                ["actorId"] = n.ActorId?.ToString() ?? string.Empty,
            };
            await push.SendAsync(tokens, Messages.PushTitle, n.Text, data, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Push notification failed");
        }
    }

    public async Task<CursorPage<NotificationDto>> ListAsync(Guid userId, string? cursor, int limit, CancellationToken ct)
    {
        limit = Math.Clamp(limit, 1, 50);
        var query = db.Notifications.AsNoTracking().Where(n => n.UserId == userId);
        if (Cursor.Decode(cursor) is { } c)
            query = query.Where(n => n.CreatedAt < c.CreatedAt || (n.CreatedAt == c.CreatedAt && n.Id.CompareTo(c.Id) < 0));
        var rows = await query.OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id).Take(limit + 1).ToListAsync(ct);
        var hasMore = rows.Count > limit;
        if (hasMore) rows.RemoveAt(limit);
        var actors = await PostQueries.UsersAsync(db, rows.Where(r => r.ActorId != null).Select(r => r.ActorId!.Value), ct);
        var items = rows.Select(n => new NotificationDto(n.Id, n.Type, n.Text,
            n.ActorId is { } a ? actors.GetValueOrDefault(a) : null, n.PostId, n.CommentId, n.TargetId, n.IsRead, n.CreatedAt)).ToList();
        return new CursorPage<NotificationDto>(items, hasMore ? new Cursor(rows[^1].CreatedAt, rows[^1].Id).Encode() : null);
    }

    public Task<int> UnreadCountAsync(Guid userId, CancellationToken ct) =>
        db.Notifications.CountAsync(n => n.UserId == userId && !n.IsRead, ct);

    /// <summary>Marks the given notifications (or all of them when Ids is empty) as read.</summary>
    public async Task MarkReadAsync(Guid userId, MarkReadRequest request, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var query = db.Notifications.Where(n => n.UserId == userId && !n.IsRead);
        if (request.Ids is { Count: > 0 } ids) query = query.Where(n => ids.Contains(n.Id));
        await query.ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, true).SetProperty(n => n.ReadAt, now), ct);
    }
}
