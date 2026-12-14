using Microsoft.EntityFrameworkCore;
using TourV.Application.Abstractions;
using TourV.Application.Common;
using TourV.Domain.Social;

namespace TourV.Application.Social;

/// <summary>
/// XH10 two-way friends. "Add" moves towards friendship (send a request, or accept the one received); "remove" moves away
/// (cancel the request sent, decline the one received, or unfriend). Accepting makes both users follow each other.
/// </summary>
public interface IFriendService
{
    Task<UserProfileDto> AddAsync(Guid me, Guid other, CancellationToken ct);
    Task<UserProfileDto> RemoveAsync(Guid me, Guid other, CancellationToken ct);
    Task<IReadOnlyList<UserSummaryDto>> FriendsAsync(Guid userId, CancellationToken ct);
    Task<FriendRequestsDto> RequestsAsync(Guid me, CancellationToken ct);
}

public sealed class FriendService(IAppDbContext db, IUserService users, INotificationService notifications, TimeProvider clock) : IFriendService
{
    /// <summary>A user can have this many pending requests sent at once (limits spam).</summary>
    public const int MaxPendingSent = 100;

    private Task<Friendship?> LinkAsync(Guid a, Guid b, CancellationToken ct) =>
        db.Friendships.FirstOrDefaultAsync(f => (f.RequesterId == a && f.AddresseeId == b) || (f.RequesterId == b && f.AddresseeId == a), ct);

    public async Task<UserProfileDto> AddAsync(Guid me, Guid other, CancellationToken ct)
    {
        if (me == other) throw AppException.BadRequest("cannot_friend_self", Messages.CannotFriendSelf);
        if (!await db.Users.AnyAsync(u => u.Id == other && !u.IsDeleted, ct)) throw AppException.NotFound(Messages.UserNotFound);
        if (await PostQueries.BlockedWith(db, me).AnyAsync(id => id == other, ct)) throw AppException.BadRequest("blocked", Messages.UserBlockedAction);

        var link = await LinkAsync(me, other, ct);
        var actor = await db.Users.Where(u => u.Id == me).Select(u => u.FullName).FirstAsync(ct);
        if (link is null)
        {
            if (await db.Friendships.CountAsync(f => f.RequesterId == me && f.Status == FriendshipStatus.Pending, ct) >= MaxPendingSent)
                throw AppException.BadRequest("too_many_friend_requests", Messages.TooManyFriendRequests(MaxPendingSent));
            var request = new Friendship { RequesterId = me, AddresseeId = other, Status = FriendshipStatus.Pending };
            db.Friendships.Add(request);
            try
            {
                await db.SaveChangesAsync(ct);
                await notifications.NotifyAsync(new NotifyCommand(other, NotificationType.FriendRequest, Messages.NotifyFriendRequest(actor), me,
                    TargetId: me), ct);
            }
            catch (DbUpdateException)
            {
                // double tap: the request already exists
            }
            // Both sent a request at the same moment: two opposite rows. Only one side resolves it (the larger id), by dropping
            // its own request and accepting the other one, so the pair ends as one accepted friendship.
            if (me.CompareTo(other) > 0
                && await db.Friendships.AnyAsync(f => f.RequesterId == other && f.AddresseeId == me && f.Status == FriendshipStatus.Pending, ct))
            {
                await db.Friendships.Where(f => f.RequesterId == me && f.AddresseeId == other).ExecuteDeleteAsync(ct);
                db.Friendships.Entry(request).State = EntityState.Detached;
                return await AddAsync(me, other, ct);
            }
        }
        else if (link.Status == FriendshipStatus.Pending && link.AddresseeId == me)
        {
            // they asked first: accepting
            link.Status = FriendshipStatus.Accepted;
            link.AcceptedAt = clock.GetUtcNow().UtcDateTime;
            foreach (var (follower, followee) in new[] { (me, other), (other, me) })
                if (!await db.Follows.AnyAsync(f => f.FollowerId == follower && f.FolloweeId == followee, ct))
                    db.Follows.Add(new Follow { FollowerId = follower, FolloweeId = followee });
            await db.SaveChangesAsync(ct);
            await notifications.NotifyAsync(new NotifyCommand(other, NotificationType.FriendAccepted, Messages.NotifyFriendAccepted(actor), me,
                TargetId: me), ct);
        }
        // already friends, or already requested: nothing to do
        return await users.GetProfileAsync(other, me, ct);
    }

    public async Task<UserProfileDto> RemoveAsync(Guid me, Guid other, CancellationToken ct)
    {
        await db.Friendships.Where(f => (f.RequesterId == me && f.AddresseeId == other) || (f.RequesterId == other && f.AddresseeId == me))
            .ExecuteDeleteAsync(ct);
        return await users.GetProfileAsync(other, me, ct);
    }

    public async Task<IReadOnlyList<UserSummaryDto>> FriendsAsync(Guid userId, CancellationToken ct)
    {
        var ids = await db.Friendships.AsNoTracking()
            .Where(f => f.Status == FriendshipStatus.Accepted && (f.RequesterId == userId || f.AddresseeId == userId))
            .Select(f => f.RequesterId == userId ? f.AddresseeId : f.RequesterId)
            .ToListAsync(ct);
        var found = await PostQueries.UsersAsync(db, ids, ct);
        return found.Values.OrderBy(u => u.FullName).ToList();
    }

    public async Task<FriendRequestsDto> RequestsAsync(Guid me, CancellationToken ct)
    {
        var pending = await db.Friendships.AsNoTracking()
            .Where(f => f.Status == FriendshipStatus.Pending && (f.RequesterId == me || f.AddresseeId == me))
            .OrderByDescending(f => f.CreatedAt)
            .Select(f => new { f.RequesterId, f.AddresseeId, f.CreatedAt })
            .ToListAsync(ct);
        var found = await PostQueries.UsersAsync(db, pending.Select(p => p.RequesterId == me ? p.AddresseeId : p.RequesterId), ct);
        List<FriendRequestDto> Pick(bool incoming) => pending
            .Where(p => incoming ? p.AddresseeId == me : p.RequesterId == me)
            .Select(p => (Id: incoming ? p.RequesterId : p.AddresseeId, p.CreatedAt))
            .Where(p => found.ContainsKey(p.Id))
            .Select(p => new FriendRequestDto(found[p.Id], p.CreatedAt)).ToList();
        return new FriendRequestsDto(Pick(incoming: true), Pick(incoming: false));
    }
}
