using Microsoft.EntityFrameworkCore;
using TourV.Application.Abstractions;
using TourV.Application.Common;
using TourV.Domain.Social;

namespace TourV.Application.Social;

/// <summary>XH09: block and unblock users, and the list of users I blocked.</summary>
public interface IBlockService
{
    Task<UserProfileDto> BlockAsync(Guid me, Guid other, CancellationToken ct);
    Task<UserProfileDto> UnblockAsync(Guid me, Guid other, CancellationToken ct);
    Task<IReadOnlyList<UserSummaryDto>> ListAsync(Guid me, CancellationToken ct);
}

public sealed class BlockService(IAppDbContext db, IUserService users) : IBlockService
{
    public async Task<UserProfileDto> BlockAsync(Guid me, Guid other, CancellationToken ct)
    {
        if (me == other) throw AppException.BadRequest("cannot_block_self", Messages.CannotBlockSelf);
        if (!await db.Users.AnyAsync(u => u.Id == other && !u.IsDeleted, ct)) throw AppException.NotFound(Messages.UserNotFound);
        if (!await db.UserBlocks.AnyAsync(b => b.BlockerId == me && b.BlockedId == other, ct))
        {
            db.UserBlocks.Add(new UserBlock { BlockerId = me, BlockedId = other });
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                // double tap: already blocked
            }
        }
        // no more following or friendship in either direction
        await db.Follows.Where(f => (f.FollowerId == me && f.FolloweeId == other) || (f.FollowerId == other && f.FolloweeId == me))
            .ExecuteDeleteAsync(ct);
        await db.Friendships.Where(f => (f.RequesterId == me && f.AddresseeId == other) || (f.RequesterId == other && f.AddresseeId == me))
            .ExecuteDeleteAsync(ct);
        return await users.GetProfileAsync(other, me, ct);
    }

    public async Task<UserProfileDto> UnblockAsync(Guid me, Guid other, CancellationToken ct)
    {
        await db.UserBlocks.Where(b => b.BlockerId == me && b.BlockedId == other).ExecuteDeleteAsync(ct);
        return await users.GetProfileAsync(other, me, ct);
    }

    public async Task<IReadOnlyList<UserSummaryDto>> ListAsync(Guid me, CancellationToken ct)
    {
        var ids = await db.UserBlocks.AsNoTracking().Where(b => b.BlockerId == me).OrderByDescending(b => b.CreatedAt)
            .Select(b => b.BlockedId).ToListAsync(ct);
        var found = await PostQueries.UsersAsync(db, ids, ct);
        return ids.Where(found.ContainsKey).Select(id => found[id]).ToList();
    }
}
