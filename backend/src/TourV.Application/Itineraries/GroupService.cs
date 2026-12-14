using FluentValidation;
using Microsoft.EntityFrameworkCore;
using TourV.Application.Abstractions;
using TourV.Application.Common;
using TourV.Application.Social;
using TourV.Application.Users;
using TourV.Domain.Social;
using TourV.Domain.Trips;

namespace TourV.Application.Itineraries;

public sealed record GroupSummaryDto(Guid Id, string Name, string? ProvinceName, DateOnly? StartDate, DateOnly? EndDate, int MemberCount, GroupRole MyRole);
public sealed record GroupMemberDto(UserSummaryDto User, GroupRole Role, DateTime JoinedAt);
public sealed record GroupDetailDto(Guid Id, string Name, string? Description, int? ProvinceId, string? ProvinceName, DateOnly? StartDate,
    DateOnly? EndDate, GroupRole MyRole, IReadOnlyList<GroupMemberDto> Members, IReadOnlyList<ItinerarySummaryDto> Itineraries,
    GroupMeetupDto? Meetup = null);
public sealed record SaveGroupRequest(string Name, string? Description, int? ProvinceId, DateOnly? StartDate, DateOnly? EndDate);
public sealed record CreateInviteRequest(int? ExpiresInHours);
public sealed record InviteDto(string Code, string Link, DateTime ExpiresAt);
public sealed record JoinGroupRequest(string Code);
/// <summary>A friend of the leader who is not in the group yet; Invited = an open invite is already waiting for an answer.</summary>
public sealed record InvitableFriendDto(UserSummaryDto User, bool Invited);
public sealed record InviteFriendRequest(Guid UserId);
/// <summary>An open invite to a group, shown to the invited friend with Accept / Decline.</summary>
public sealed record GroupMemberInviteDto(Guid Id, Guid GroupId, string GroupName, string? ProvinceName, DateOnly? StartDate,
    int MemberCount, UserSummaryDto? Inviter, DateTime ExpiresAt);

/// <summary>
/// NH01: create a group, invite with an expiring code, leave; the leader manages members.
/// Chốt 06/12/2026: the leader can also invite a friend (XH10), who joins only after accepting.
/// </summary>
public interface IGroupService
{
    Task<IReadOnlyList<GroupSummaryDto>> ListAsync(Guid userId, CancellationToken ct);
    Task<GroupDetailDto> GetAsync(Guid userId, Guid id, CancellationToken ct);
    Task<GroupDetailDto> CreateAsync(Guid userId, SaveGroupRequest request, CancellationToken ct);
    Task<GroupDetailDto> UpdateAsync(Guid userId, Guid id, SaveGroupRequest request, CancellationToken ct);
    Task DeleteAsync(Guid userId, Guid id, CancellationToken ct);
    Task<InviteDto> CreateInviteAsync(Guid userId, Guid id, CreateInviteRequest request, CancellationToken ct);
    Task<GroupDetailDto> JoinAsync(Guid userId, JoinGroupRequest request, CancellationToken ct);
    Task LeaveAsync(Guid userId, Guid id, CancellationToken ct);
    Task<GroupDetailDto> RemoveMemberAsync(Guid userId, Guid id, Guid memberId, CancellationToken ct);
    Task<GroupDetailDto> MakeLeaderAsync(Guid userId, Guid id, Guid memberId, CancellationToken ct);
    Task<IReadOnlyList<InvitableFriendDto>> InvitableFriendsAsync(Guid userId, Guid id, CancellationToken ct);
    Task InviteFriendAsync(Guid userId, Guid id, InviteFriendRequest request, CancellationToken ct);
    Task<IReadOnlyList<GroupMemberInviteDto>> MyInvitesAsync(Guid userId, CancellationToken ct);
    /// <summary>Accept: the group the user just joined. Decline: null.</summary>
    Task<GroupDetailDto?> RespondInviteAsync(Guid userId, Guid inviteId, bool accept, CancellationToken ct);
}

public sealed class GroupService(IAppDbContext db, IItineraryService itineraries, INotificationService notifications, TimeProvider clock)
    : IGroupService
{
    public const int DefaultInviteHours = 72;
    public const int MaxInviteHours = 24 * 30;

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<IReadOnlyList<GroupSummaryDto>> ListAsync(Guid userId, CancellationToken ct) =>
        await (from m in db.TripGroupMembers.AsNoTracking()
               join g in db.TripGroups on m.GroupId equals g.Id
               where m.UserId == userId
               orderby g.StartDate descending, g.CreatedAt descending
               select new GroupSummaryDto(g.Id, g.Name, db.Provinces.Where(p => p.Id == g.ProvinceId).Select(p => p.Name).FirstOrDefault(),
                   g.StartDate, g.EndDate, g.Members.Count, m.Role))
            .ToListAsync(ct);

    public async Task<GroupDetailDto> GetAsync(Guid userId, Guid id, CancellationToken ct)
    {
        var g = await db.TripGroups.AsNoTracking().Include(x => x.Members).FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw AppException.NotFound(Messages.GroupNotFound);
        var me = g.Members.FirstOrDefault(m => m.UserId == userId) ?? throw AppException.NotFound(Messages.GroupNotFound);
        var users = await PostQueries.UsersAsync(db, g.Members.Select(m => m.UserId), ct);
        var province = g.ProvinceId is { } pid ? await db.Provinces.Where(p => p.Id == pid).Select(p => p.Name).FirstOrDefaultAsync(ct) : null;
        var plans = (await itineraries.ListAsync(userId, ct)).Where(i => i.GroupId == id).ToList();
        return new GroupDetailDto(g.Id, g.Name, g.Description, g.ProvinceId, province, g.StartDate, g.EndDate, me.Role,
            g.Members.OrderByDescending(m => m.Role).ThenBy(m => m.CreatedAt)
                .Select(m => new GroupMemberDto(users[m.UserId], m.Role, m.CreatedAt)).ToList(),
            plans, await GroupCollaborationService.MeetupAsync(db, g, ct));
    }

    public async Task<GroupDetailDto> CreateAsync(Guid userId, SaveGroupRequest request, CancellationToken ct)
    {
        await EnsureProvinceAsync(request.ProvinceId, ct);
        var g = new TripGroup();
        Apply(g, request);
        g.Members.Add(new TripGroupMember { GroupId = g.Id, UserId = userId, Role = GroupRole.Leader });
        db.TripGroups.Add(g);
        await db.SaveChangesAsync(ct);
        return await GetAsync(userId, g.Id, ct);
    }

    public async Task<GroupDetailDto> UpdateAsync(Guid userId, Guid id, SaveGroupRequest request, CancellationToken ct)
    {
        var g = await LeaderGroupAsync(userId, id, ct);
        await EnsureProvinceAsync(request.ProvinceId, ct);
        Apply(g, request);
        await db.SaveChangesAsync(ct);
        return await GetAsync(userId, id, ct);
    }

    public async Task DeleteAsync(Guid userId, Guid id, CancellationToken ct)
    {
        var g = await LeaderGroupAsync(userId, id, ct);
        db.TripGroups.Remove(g);
        await db.SaveChangesAsync(ct);
    }

    public async Task<InviteDto> CreateInviteAsync(Guid userId, Guid id, CreateInviteRequest request, CancellationToken ct)
    {
        await LeaderGroupAsync(userId, id, ct);
        var invite = new GroupInvite
        {
            GroupId = id, Code = GroupInvite.NewCode(), CreatedById = userId,
            ExpiresAt = Now.AddHours(request.ExpiresInHours ?? DefaultInviteHours),
        };
        db.GroupInvites.Add(invite);
        await db.SaveChangesAsync(ct);
        return new InviteDto(invite.Code, $"tourv://groups/join?code={invite.Code}", invite.ExpiresAt);
    }

    public async Task<GroupDetailDto> JoinAsync(Guid userId, JoinGroupRequest request, CancellationToken ct)
    {
        var code = request.Code.Trim().ToUpperInvariant();
        var invite = await db.GroupInvites.FirstOrDefaultAsync(i => i.Code == code, ct);
        if (invite is null || !invite.IsUsable(Now)) throw AppException.BadRequest("invite_invalid", Messages.InviteInvalid);

        if (!await db.TripGroupMembers.AnyAsync(m => m.GroupId == invite.GroupId && m.UserId == userId, ct))
        {
            db.TripGroupMembers.Add(new TripGroupMember { GroupId = invite.GroupId, UserId = userId, Role = GroupRole.Member });
            invite.UseCount++;
            // a friend invite to the same group is answered by joining with the code
            var friendInvite = await db.GroupMemberInvites.FirstOrDefaultAsync(i => i.GroupId == invite.GroupId && i.InviteeId == userId, ct);
            if (friendInvite is not null && friendInvite.IsOpen(Now)) friendInvite.Respond(accept: true, Now);
            await db.SaveChangesAsync(ct);
            await NotifyJoinedAsync(userId, invite.GroupId, ct);
        }
        return await GetAsync(userId, invite.GroupId, ct);
    }

    private async Task NotifyJoinedAsync(Guid userId, Guid groupId, CancellationToken ct)
    {
        var actor = await db.Users.Where(u => u.Id == userId).Select(u => u.FullName).FirstAsync(ct);
        var group = await db.TripGroups.Where(g => g.Id == groupId).Select(g => g.Name).FirstAsync(ct);
        var leaders = await db.TripGroupMembers.Where(m => m.GroupId == groupId && m.Role == GroupRole.Leader).Select(m => m.UserId).ToListAsync(ct);
        foreach (var leader in leaders)
            await notifications.NotifyAsync(new NotifyCommand(leader, NotificationType.GroupInvite, Messages.NotifyGroupJoined(actor, group),
                userId, TargetId: groupId), ct);
    }

    private Task<List<Guid>> FriendIdsAsync(Guid userId, CancellationToken ct) =>
        db.Friendships.AsNoTracking()
            .Where(f => f.Status == FriendshipStatus.Accepted && (f.RequesterId == userId || f.AddresseeId == userId))
            .Select(f => f.RequesterId == userId ? f.AddresseeId : f.RequesterId)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<InvitableFriendDto>> InvitableFriendsAsync(Guid userId, Guid id, CancellationToken ct)
    {
        await LeaderGroupAsync(userId, id, ct);
        var members = await db.TripGroupMembers.Where(m => m.GroupId == id).Select(m => m.UserId).ToListAsync(ct);
        var friendIds = (await FriendIdsAsync(userId, ct)).Except(members).ToList();
        var now = Now;
        var invited = (await db.GroupMemberInvites.AsNoTracking()
                .Where(i => i.GroupId == id && friendIds.Contains(i.InviteeId) && i.Status == GroupMemberInviteStatus.Pending)
                .Select(i => new { i.InviteeId, i.ExpiresAt }).ToListAsync(ct))
            .Where(i => now < i.ExpiresAt).Select(i => i.InviteeId).ToHashSet();
        var users = await PostQueries.UsersAsync(db, friendIds, ct); // deleted accounts are left out
        return users.Values.OrderBy(u => invited.Contains(u.Id)).ThenBy(u => u.FullName)
            .Select(u => new InvitableFriendDto(u, invited.Contains(u.Id))).ToList();
    }

    public async Task InviteFriendAsync(Guid userId, Guid id, InviteFriendRequest request, CancellationToken ct)
    {
        var group = await LeaderGroupAsync(userId, id, ct);
        var friendId = request.UserId;
        if (await db.TripGroupMembers.AnyAsync(m => m.GroupId == id && m.UserId == friendId, ct))
            throw AppException.BadRequest("already_member", Messages.GroupAlreadyMember);
        if (!(await FriendIdsAsync(userId, ct)).Contains(friendId) || !await db.Users.AnyAsync(u => u.Id == friendId && !u.IsDeleted, ct))
            throw AppException.BadRequest("not_friends", Messages.GroupInviteFriendsOnly);

        var invite = await db.GroupMemberInvites.FirstOrDefaultAsync(i => i.GroupId == id && i.InviteeId == friendId, ct);
        var stillOpen = invite is not null && invite.IsOpen(Now); // still waiting: renew the 72 h, but no second notification
        if (invite is null)
        {
            invite = new GroupMemberInvite { GroupId = id, InviteeId = friendId };
            db.GroupMemberInvites.Add(invite);
        }
        invite.Renew(userId, Now);
        await db.SaveChangesAsync(ct);
        if (stillOpen) return;

        var actor = await db.Users.Where(u => u.Id == userId).Select(u => u.FullName).FirstAsync(ct);
        await notifications.NotifyAsync(new NotifyCommand(friendId, NotificationType.GroupMemberInvite,
            Messages.NotifyGroupInvited(actor, group.Name), userId, TargetId: id), ct);
    }

    public async Task<IReadOnlyList<GroupMemberInviteDto>> MyInvitesAsync(Guid userId, CancellationToken ct)
    {
        var now = Now;
        var rows = await (from i in db.GroupMemberInvites.AsNoTracking()
                          join g in db.TripGroups on i.GroupId equals g.Id
                          where i.InviteeId == userId && i.Status == GroupMemberInviteStatus.Pending && i.ExpiresAt > now
                                && !db.TripGroupMembers.Any(m => m.GroupId == g.Id && m.UserId == userId)
                          orderby i.UpdatedAt descending
                          select new
                          {
                              i.Id, i.GroupId, g.Name, Province = db.Provinces.Where(p => p.Id == g.ProvinceId).Select(p => p.Name).FirstOrDefault(),
                              g.StartDate, Members = g.Members.Count, i.InviterId, i.ExpiresAt,
                          }).ToListAsync(ct);
        var inviters = await PostQueries.UsersAsync(db, rows.Select(r => r.InviterId), ct);
        return rows.Select(r => new GroupMemberInviteDto(r.Id, r.GroupId, r.Name, r.Province, r.StartDate, r.Members,
            inviters.GetValueOrDefault(r.InviterId), r.ExpiresAt)).ToList();
    }

    public async Task<GroupDetailDto?> RespondInviteAsync(Guid userId, Guid inviteId, bool accept, CancellationToken ct)
    {
        var invite = await db.GroupMemberInvites.FirstOrDefaultAsync(i => i.Id == inviteId && i.InviteeId == userId, ct)
                     ?? throw AppException.NotFound(Messages.GroupInviteClosed);
        if (!invite.IsOpen(Now) || !await db.TripGroups.AnyAsync(g => g.Id == invite.GroupId, ct))
            throw AppException.BadRequest("invite_closed", Messages.GroupInviteClosed);
        invite.Respond(accept, Now);
        var joined = false;
        if (accept && !await db.TripGroupMembers.AnyAsync(m => m.GroupId == invite.GroupId && m.UserId == userId, ct))
        {
            db.TripGroupMembers.Add(new TripGroupMember { GroupId = invite.GroupId, UserId = userId, Role = GroupRole.Member });
            joined = true;
        }
        await db.SaveChangesAsync(ct);
        if (joined) await NotifyJoinedAsync(userId, invite.GroupId, ct);
        return accept ? await GetAsync(userId, invite.GroupId, ct) : null;
    }

    /// <summary>When the leader leaves, the longest-standing member becomes leader; the last member leaving deletes the group.</summary>
    public async Task LeaveAsync(Guid userId, Guid id, CancellationToken ct)
    {
        var members = await db.TripGroupMembers.Where(m => m.GroupId == id).OrderBy(m => m.CreatedAt).ToListAsync(ct);
        var me = members.FirstOrDefault(m => m.UserId == userId) ?? throw AppException.NotFound(Messages.GroupNotFound);
        var others = members.Where(m => m.UserId != userId).ToList();
        if (others.Count == 0)
        {
            var g = await db.TripGroups.FirstAsync(x => x.Id == id, ct);
            db.TripGroups.Remove(g);
        }
        else
        {
            if (me.Role == GroupRole.Leader && others.All(o => o.Role != GroupRole.Leader)) others[0].Role = GroupRole.Leader;
            db.TripGroupMembers.Remove(me);
            // Collaboration (2026-12-13): checklist items of a member who leaves go back to "nobody".
            await db.GroupChecklistItems.Where(i => i.GroupId == id && i.AssigneeUserId == userId)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.AssigneeUserId, (Guid?)null), ct);
        }
        await db.SaveChangesAsync(ct);
    }

    public async Task<GroupDetailDto> RemoveMemberAsync(Guid userId, Guid id, Guid memberId, CancellationToken ct)
    {
        await LeaderGroupAsync(userId, id, ct);
        if (memberId == userId) throw AppException.BadRequest("cannot_remove_self", Messages.CannotRemoveSelf);
        var removed = await db.TripGroupMembers.Where(m => m.GroupId == id && m.UserId == memberId).ExecuteDeleteAsync(ct);
        if (removed == 0) throw AppException.NotFound(Messages.UserNotFound);
        await db.GroupChecklistItems.Where(i => i.GroupId == id && i.AssigneeUserId == memberId)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.AssigneeUserId, (Guid?)null), ct);
        return await GetAsync(userId, id, ct);
    }

    public async Task<GroupDetailDto> MakeLeaderAsync(Guid userId, Guid id, Guid memberId, CancellationToken ct)
    {
        await LeaderGroupAsync(userId, id, ct);
        var members = await db.TripGroupMembers.Where(m => m.GroupId == id && (m.UserId == userId || m.UserId == memberId)).ToListAsync(ct);
        var target = members.FirstOrDefault(m => m.UserId == memberId) ?? throw AppException.NotFound(Messages.UserNotFound);
        target.Role = GroupRole.Leader;
        if (memberId != userId) members.First(m => m.UserId == userId).Role = GroupRole.Member;
        await db.SaveChangesAsync(ct);
        return await GetAsync(userId, id, ct);
    }

    private async Task<TripGroup> LeaderGroupAsync(Guid userId, Guid id, CancellationToken ct)
    {
        var g = await db.TripGroups.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound(Messages.GroupNotFound);
        var role = await db.TripGroupMembers.Where(m => m.GroupId == id && m.UserId == userId).Select(m => (GroupRole?)m.Role).FirstOrDefaultAsync(ct);
        if (role is null) throw AppException.NotFound(Messages.GroupNotFound);
        if (role != GroupRole.Leader) throw AppException.Forbidden("leader_only", Messages.GroupLeaderOnly);
        return g;
    }

    private async Task EnsureProvinceAsync(int? provinceId, CancellationToken ct)
    {
        if (provinceId is { } id && !await db.Provinces.AnyAsync(p => p.Id == id, ct))
            throw AppException.Validation(new Dictionary<string, string[]> { ["provinceId"] = [Messages.ProvinceNotFound] });
    }

    private static void Apply(TripGroup g, SaveGroupRequest r)
    {
        g.Name = r.Name.Trim();
        g.Description = string.IsNullOrWhiteSpace(r.Description) ? null : r.Description.Trim();
        g.ProvinceId = r.ProvinceId;
        g.StartDate = r.StartDate;
        g.EndDate = r.EndDate;
    }
}

/// <summary>TK06: leave every group (leadership is handed over) and delete personal itineraries.</summary>
public sealed class TripDataEraser(IAppDbContext db, IGroupService groups) : IAccountDataEraser
{
    public async Task EraseAsync(Guid userId, CancellationToken ct)
    {
        var groupIds = await db.TripGroupMembers.Where(m => m.UserId == userId).Select(m => m.GroupId).ToListAsync(ct);
        foreach (var id in groupIds) await groups.LeaveAsync(userId, id, ct);
        await db.GroupMemberInvites.Where(i => i.InviteeId == userId || i.InviterId == userId).ExecuteDeleteAsync(ct);
        await db.GroupPollVotes.Where(v => v.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Itineraries.Where(i => i.OwnerId == userId).ExecuteDeleteAsync(ct);
    }
}

internal sealed class SaveGroupRequestValidator : AbstractValidator<SaveGroupRequest>
{
    public SaveGroupRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage(Messages.GroupNameRequired).MaximumLength(TripGroup.NameMaxLength);
        RuleFor(x => x.Description).MaximumLength(500);
        RuleFor(x => x).Must(x => x.StartDate is null || x.EndDate is null || x.EndDate >= x.StartDate)
            .WithName("endDate").WithMessage(Messages.GroupDatesInvalid);
    }
}

internal sealed class CreateInviteRequestValidator : AbstractValidator<CreateInviteRequest>
{
    public CreateInviteRequestValidator() =>
        RuleFor(x => x.ExpiresInHours).InclusiveBetween(1, GroupService.MaxInviteHours).When(x => x.ExpiresInHours.HasValue)
            .WithMessage(Messages.InviteHours(GroupService.MaxInviteHours));
}

internal sealed class InviteFriendRequestValidator : AbstractValidator<InviteFriendRequest>
{
    public InviteFriendRequestValidator() => RuleFor(x => x.UserId).NotEmpty();
}

internal sealed class JoinGroupRequestValidator : AbstractValidator<JoinGroupRequest>
{
    public JoinGroupRequestValidator() => RuleFor(x => x.Code).NotEmpty().WithMessage(Messages.InviteInvalid).MaximumLength(20);
}
