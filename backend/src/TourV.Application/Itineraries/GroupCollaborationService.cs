using FluentValidation;
using Microsoft.EntityFrameworkCore;
using TourV.Application.Abstractions;
using TourV.Application.Common;
using TourV.Application.Social;
using TourV.Domain.Social;
using TourV.Domain.Trips;

namespace TourV.Application.Itineraries;

/// <summary>Meetup pin of a group. Place fields are null when the leader typed a meeting point that is not a TourV place.</summary>
public sealed record GroupMeetupDto(string Title, DateTime At, string? Note, Guid? PlaceId, string? PlaceName, string? Address,
    double? Latitude, double? Longitude);

public sealed record SaveMeetupRequest(string Title, DateTime At, string? Note, Guid? PlaceId);

public sealed record GroupPollOptionDto(Guid Id, string Text, int Votes, int Percent);

/// <summary>MyOptionId: the viewer's vote (null = not voted). Percent of the options adds up to 100 when someone voted.</summary>
public sealed record GroupPollDto(Guid Id, string Question, UserSummaryDto CreatedBy, bool IsClosed, DateTime? ClosedAt, int TotalVotes,
    Guid? MyOptionId, bool CanManage, IReadOnlyList<GroupPollOptionDto> Options, DateTime CreatedAt);

public sealed record CreatePollRequest(string Question, IReadOnlyList<string> Options);

public sealed record VotePollRequest(Guid OptionId);

/// <summary>CanEdit: edit the title / delete (creator or leader).</summary>
public sealed record GroupChecklistItemDto(Guid Id, string Title, UserSummaryDto? Assignee, bool IsDone, UserSummaryDto CreatedBy, bool CanEdit,
    DateTime CreatedAt);

/// <summary>IsLeader: the viewer can assign items to any member. Items: not done first, then oldest first.</summary>
public sealed record GroupChecklistDto(Guid GroupId, bool IsLeader, int DoneCount, IReadOnlyList<GroupChecklistItemDto> Items);

public sealed record SaveChecklistItemRequest(string Title);

/// <summary>UserId null = nobody (give the item back).</summary>
public sealed record AssignChecklistItemRequest(Guid? UserId);

public sealed record SetChecklistDoneRequest(bool IsDone);

/// <summary>CanDelete: the author or the leader. Author shows "Tài khoản đã xóa" for an erased account.</summary>
public sealed record GroupMessageDto(Guid Id, string Content, UserSummaryDto Author, bool IsPinned, bool CanDelete, DateTime CreatedAt);

/// <summary>
/// Items: newest first, cursor paged. Pinned: every pinned note (newest first), only on the first page (cursor empty),
/// so the app can show them above the discussion. IsLeader: the viewer can pin.
/// </summary>
public sealed record GroupMessagesDto(bool IsLeader, IReadOnlyList<GroupMessageDto> Pinned, IReadOnlyList<GroupMessageDto> Items, string? NextCursor);

public sealed record PostGroupMessageRequest(string Content);

public sealed record PinGroupMessageRequest(bool IsPinned);

/// <summary>
/// Group collaboration (decided 2026-12-13), REST only (no realtime): meetup pin set by the leader, discussion / notes, quick polls,
/// shared checklist. Every call needs membership; an outsider gets 404 "group not found" like the other group endpoints.
/// </summary>
public interface IGroupCollaborationService
{
    Task<GroupMeetupDto> SetMeetupAsync(Guid userId, Guid groupId, SaveMeetupRequest request, CancellationToken ct);
    Task ClearMeetupAsync(Guid userId, Guid groupId, CancellationToken ct);

    Task<IReadOnlyList<GroupPollDto>> ListPollsAsync(Guid userId, Guid groupId, CancellationToken ct);
    Task<GroupPollDto> CreatePollAsync(Guid userId, Guid groupId, CreatePollRequest request, CancellationToken ct);
    Task<GroupPollDto> VoteAsync(Guid userId, Guid groupId, Guid pollId, VotePollRequest request, CancellationToken ct);
    Task<GroupPollDto> ClosePollAsync(Guid userId, Guid groupId, Guid pollId, CancellationToken ct);
    Task DeletePollAsync(Guid userId, Guid groupId, Guid pollId, CancellationToken ct);

    Task<GroupChecklistDto> ChecklistAsync(Guid userId, Guid groupId, CancellationToken ct);
    Task<GroupChecklistDto> AddChecklistItemAsync(Guid userId, Guid groupId, SaveChecklistItemRequest request, CancellationToken ct);
    Task<GroupChecklistDto> UpdateChecklistItemAsync(Guid userId, Guid groupId, Guid itemId, SaveChecklistItemRequest request, CancellationToken ct);
    Task<GroupChecklistDto> AssignChecklistItemAsync(Guid userId, Guid groupId, Guid itemId, AssignChecklistItemRequest request, CancellationToken ct);
    Task<GroupChecklistDto> SetChecklistItemDoneAsync(Guid userId, Guid groupId, Guid itemId, SetChecklistDoneRequest request, CancellationToken ct);
    Task<GroupChecklistDto> DeleteChecklistItemAsync(Guid userId, Guid groupId, Guid itemId, CancellationToken ct);

    Task<GroupMessagesDto> MessagesAsync(Guid userId, Guid groupId, string? cursor, int limit, CancellationToken ct);
    Task<GroupMessageDto> PostMessageAsync(Guid userId, Guid groupId, PostGroupMessageRequest request, CancellationToken ct);
    Task<GroupMessageDto> PinMessageAsync(Guid userId, Guid groupId, Guid messageId, PinGroupMessageRequest request, CancellationToken ct);
    Task DeleteMessageAsync(Guid userId, Guid groupId, Guid messageId, CancellationToken ct);
}

public sealed class GroupCollaborationService(IAppDbContext db, INotificationService notifications, TimeProvider clock) : IGroupCollaborationService
{
    public const int MaxPollsListed = 50;

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    // ---------- Meetup pin ----------

    public async Task<GroupMeetupDto> SetMeetupAsync(Guid userId, Guid groupId, SaveMeetupRequest request, CancellationToken ct)
    {
        var members = await MembersAsync(userId, groupId, ct);
        if (members[userId] != GroupRole.Leader) throw AppException.Forbidden("leader_only", Messages.GroupLeaderOnly);
        if (request.PlaceId is { } placeId && !await db.Places.AnyAsync(p => p.Id == placeId && p.Status == Domain.Places.PlaceStatus.Approved && !p.IsDeleted, ct))
            throw AppException.Validation(new Dictionary<string, string[]> { ["placeId"] = [Messages.PlaceNotFound] });

        var group = await db.TripGroups.FirstAsync(g => g.Id == groupId, ct);
        group.MeetupTitle = request.Title.Trim();
        group.MeetupAt = request.At.ToUniversalTime();
        group.MeetupNote = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
        group.MeetupPlaceId = request.PlaceId;
        await db.SaveChangesAsync(ct);

        var actor = await ActorAsync(userId, ct);
        foreach (var to in members.Keys.Where(id => id != userId))
            await notifications.NotifyAsync(new NotifyCommand(to, NotificationType.GroupMeetup, Messages.NotifyGroupMeetup(actor, group.Name),
                userId, TargetId: groupId), ct);
        return (await MeetupAsync(db, group, ct))!;
    }

    public async Task ClearMeetupAsync(Guid userId, Guid groupId, CancellationToken ct)
    {
        var members = await MembersAsync(userId, groupId, ct);
        if (members[userId] != GroupRole.Leader) throw AppException.Forbidden("leader_only", Messages.GroupLeaderOnly);
        var group = await db.TripGroups.FirstAsync(g => g.Id == groupId, ct);
        group.MeetupTitle = null;
        group.MeetupAt = null;
        group.MeetupNote = null;
        group.MeetupPlaceId = null;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>The group's meetup pin, or null. Used by the group detail too.</summary>
    internal static async Task<GroupMeetupDto?> MeetupAsync(IAppDbContext db, TripGroup g, CancellationToken ct)
    {
        if (g.MeetupTitle is null || g.MeetupAt is null) return null;
        var place = g.MeetupPlaceId is { } pid
            ? await db.Places.AsNoTracking().Where(p => p.Id == pid && !p.IsDeleted)
                .Select(p => new { p.Id, p.Name, p.Address, Lat = p.Location.Y, Lng = p.Location.X }).FirstOrDefaultAsync(ct)
            : null;
        return new GroupMeetupDto(g.MeetupTitle, DateTime.SpecifyKind(g.MeetupAt.Value, DateTimeKind.Utc), g.MeetupNote, place?.Id, place?.Name,
            place?.Address, place?.Lat, place?.Lng);
    }

    // ---------- Polls ----------

    public async Task<IReadOnlyList<GroupPollDto>> ListPollsAsync(Guid userId, Guid groupId, CancellationToken ct)
    {
        var members = await MembersAsync(userId, groupId, ct);
        var polls = await db.GroupPolls.AsNoTracking().Include(p => p.Options).Include(p => p.Votes).Where(p => p.GroupId == groupId)
            .OrderBy(p => p.ClosedAt != null).ThenByDescending(p => p.CreatedAt).Take(MaxPollsListed).ToListAsync(ct);
        var users = await PostQueries.UsersAsync(db, polls.Select(p => p.CreatedById), ct);
        return polls.Select(p => ToDto(p, userId, members[userId], users)).ToList();
    }

    public async Task<GroupPollDto> CreatePollAsync(Guid userId, Guid groupId, CreatePollRequest request, CancellationToken ct)
    {
        var members = await MembersAsync(userId, groupId, ct);
        var options = GroupCollaboration.CleanOptions(request.Options);
        if (options.Count is < GroupCollaboration.MinPollOptions or > GroupCollaboration.MaxPollOptions)
            throw AppException.Validation(new Dictionary<string, string[]> { ["options"] = [Messages.PollOptionsInvalid] });

        var poll = new GroupPoll { GroupId = groupId, CreatedById = userId, Question = request.Question.Trim() };
        poll.Options.AddRange(options.Select((text, i) => new GroupPollOption { PollId = poll.Id, Text = text, Order = i }));
        db.GroupPolls.Add(poll);
        await db.SaveChangesAsync(ct);

        var groupName = await db.TripGroups.Where(g => g.Id == groupId).Select(g => g.Name).FirstAsync(ct);
        var actor = await ActorAsync(userId, ct);
        foreach (var to in members.Keys.Where(id => id != userId))
            await notifications.NotifyAsync(new NotifyCommand(to, NotificationType.GroupPoll, Messages.NotifyGroupPoll(actor, groupName, poll.Question),
                userId, TargetId: groupId), ct);
        return await PollDtoAsync(userId, groupId, poll.Id, members, ct);
    }

    /// <summary>One vote per member; voting again changes the vote. Closed polls take no vote.</summary>
    public async Task<GroupPollDto> VoteAsync(Guid userId, Guid groupId, Guid pollId, VotePollRequest request, CancellationToken ct)
    {
        var members = await MembersAsync(userId, groupId, ct);
        var poll = await PollAsync(groupId, pollId, ct);
        if (poll.IsClosed) throw AppException.BadRequest("poll_closed", Messages.PollClosed);
        if (poll.Options.All(o => o.Id != request.OptionId)) throw AppException.BadRequest("poll_option_invalid", Messages.PollOptionInvalid);

        var vote = poll.Votes.FirstOrDefault(v => v.UserId == userId);
        if (vote is null) db.GroupPollVotes.Add(new GroupPollVote { PollId = pollId, UserId = userId, OptionId = request.OptionId });
        else vote.OptionId = request.OptionId;
        await db.SaveChangesAsync(ct);
        return await PollDtoAsync(userId, groupId, pollId, members, ct);
    }

    public async Task<GroupPollDto> ClosePollAsync(Guid userId, Guid groupId, Guid pollId, CancellationToken ct)
    {
        var members = await MembersAsync(userId, groupId, ct);
        var poll = await PollAsync(groupId, pollId, ct);
        if (!GroupCollaboration.CanManage(members[userId], userId, poll.CreatedById))
            throw AppException.Forbidden("poll_forbidden", Messages.PollManageNotAllowed);
        poll.ClosedAt ??= Now;
        await db.SaveChangesAsync(ct);
        return await PollDtoAsync(userId, groupId, pollId, members, ct);
    }

    public async Task DeletePollAsync(Guid userId, Guid groupId, Guid pollId, CancellationToken ct)
    {
        var members = await MembersAsync(userId, groupId, ct);
        var poll = await PollAsync(groupId, pollId, ct);
        if (!GroupCollaboration.CanManage(members[userId], userId, poll.CreatedById))
            throw AppException.Forbidden("poll_forbidden", Messages.PollManageNotAllowed);
        db.GroupPolls.Remove(poll);
        await db.SaveChangesAsync(ct);
    }

    private async Task<GroupPoll> PollAsync(Guid groupId, Guid pollId, CancellationToken ct) =>
        await db.GroupPolls.Include(p => p.Options).Include(p => p.Votes).FirstOrDefaultAsync(p => p.Id == pollId && p.GroupId == groupId, ct)
        ?? throw AppException.NotFound(Messages.PollNotFound);

    private async Task<GroupPollDto> PollDtoAsync(Guid userId, Guid groupId, Guid pollId, IReadOnlyDictionary<Guid, GroupRole> members,
        CancellationToken ct)
    {
        var poll = await db.GroupPolls.AsNoTracking().Include(p => p.Options).Include(p => p.Votes)
            .FirstAsync(p => p.Id == pollId && p.GroupId == groupId, ct);
        var users = await PostQueries.UsersAsync(db, [poll.CreatedById], ct);
        return ToDto(poll, userId, members[userId], users);
    }

    private static GroupPollDto ToDto(GroupPoll p, Guid viewer, GroupRole viewerRole, IReadOnlyDictionary<Guid, UserSummaryDto> users)
    {
        var options = p.Options.OrderBy(o => o.Order).ToList();
        var counts = options.Select(o => p.Votes.Count(v => v.OptionId == o.Id)).ToList();
        var percents = GroupCollaboration.Percentages(counts);
        return new GroupPollDto(p.Id, p.Question, users.GetValueOrDefault(p.CreatedById) ?? new UserSummaryDto(p.CreatedById, "?", null),
            p.IsClosed, p.ClosedAt is { } c ? DateTime.SpecifyKind(c, DateTimeKind.Utc) : null, counts.Sum(),
            p.Votes.FirstOrDefault(v => v.UserId == viewer)?.OptionId, GroupCollaboration.CanManage(viewerRole, viewer, p.CreatedById),
            options.Select((o, i) => new GroupPollOptionDto(o.Id, o.Text, counts[i], percents[i])).ToList(),
            DateTime.SpecifyKind(p.CreatedAt, DateTimeKind.Utc));
    }

    // ---------- Checklist ----------

    public async Task<GroupChecklistDto> ChecklistAsync(Guid userId, Guid groupId, CancellationToken ct)
    {
        var members = await MembersAsync(userId, groupId, ct);
        return await ChecklistDtoAsync(userId, groupId, members, ct);
    }

    public async Task<GroupChecklistDto> AddChecklistItemAsync(Guid userId, Guid groupId, SaveChecklistItemRequest request, CancellationToken ct)
    {
        var members = await MembersAsync(userId, groupId, ct);
        db.GroupChecklistItems.Add(new GroupChecklistItem { GroupId = groupId, CreatedById = userId, Title = request.Title.Trim() });
        await db.SaveChangesAsync(ct);
        return await ChecklistDtoAsync(userId, groupId, members, ct);
    }

    public async Task<GroupChecklistDto> UpdateChecklistItemAsync(Guid userId, Guid groupId, Guid itemId, SaveChecklistItemRequest request,
        CancellationToken ct)
    {
        var members = await MembersAsync(userId, groupId, ct);
        var item = await EditableItemAsync(userId, groupId, itemId, members, ct);
        item.Title = request.Title.Trim();
        await db.SaveChangesAsync(ct);
        return await ChecklistDtoAsync(userId, groupId, members, ct);
    }

    public async Task<GroupChecklistDto> AssignChecklistItemAsync(Guid userId, Guid groupId, Guid itemId, AssignChecklistItemRequest request,
        CancellationToken ct)
    {
        var members = await MembersAsync(userId, groupId, ct);
        var item = await ItemAsync(groupId, itemId, ct);
        if (request.UserId is { } target && !members.ContainsKey(target))
            throw AppException.BadRequest("assignee_not_member", Messages.ChecklistAssigneeNotMember);
        if (!GroupCollaboration.CanAssign(members[userId], userId, item.AssigneeUserId, request.UserId))
            throw AppException.Forbidden("checklist_assign_forbidden", Messages.ChecklistAssignNotAllowed);
        item.AssigneeUserId = request.UserId;
        await db.SaveChangesAsync(ct);
        return await ChecklistDtoAsync(userId, groupId, members, ct);
    }

    /// <summary>Any member ticks an item done (or not done): the group shares the list.</summary>
    public async Task<GroupChecklistDto> SetChecklistItemDoneAsync(Guid userId, Guid groupId, Guid itemId, SetChecklistDoneRequest request,
        CancellationToken ct)
    {
        var members = await MembersAsync(userId, groupId, ct);
        var item = await ItemAsync(groupId, itemId, ct);
        item.IsDone = request.IsDone;
        await db.SaveChangesAsync(ct);
        return await ChecklistDtoAsync(userId, groupId, members, ct);
    }

    public async Task<GroupChecklistDto> DeleteChecklistItemAsync(Guid userId, Guid groupId, Guid itemId, CancellationToken ct)
    {
        var members = await MembersAsync(userId, groupId, ct);
        db.GroupChecklistItems.Remove(await EditableItemAsync(userId, groupId, itemId, members, ct));
        await db.SaveChangesAsync(ct);
        return await ChecklistDtoAsync(userId, groupId, members, ct);
    }

    private async Task<GroupChecklistItem> ItemAsync(Guid groupId, Guid itemId, CancellationToken ct) =>
        await db.GroupChecklistItems.FirstOrDefaultAsync(i => i.Id == itemId && i.GroupId == groupId, ct)
        ?? throw AppException.NotFound(Messages.ChecklistItemNotFound);

    private async Task<GroupChecklistItem> EditableItemAsync(Guid userId, Guid groupId, Guid itemId, IReadOnlyDictionary<Guid, GroupRole> members,
        CancellationToken ct)
    {
        var item = await ItemAsync(groupId, itemId, ct);
        if (!GroupCollaboration.CanManage(members[userId], userId, item.CreatedById))
            throw AppException.Forbidden("checklist_forbidden", Messages.ChecklistEditNotAllowed);
        return item;
    }

    private async Task<GroupChecklistDto> ChecklistDtoAsync(Guid userId, Guid groupId, IReadOnlyDictionary<Guid, GroupRole> members, CancellationToken ct)
    {
        var items = await db.GroupChecklistItems.AsNoTracking().Where(i => i.GroupId == groupId)
            .OrderBy(i => i.IsDone).ThenBy(i => i.CreatedAt).ToListAsync(ct);
        var users = await PostQueries.UsersAsync(db,
            items.Select(i => i.CreatedById).Concat(items.Where(i => i.AssigneeUserId.HasValue).Select(i => i.AssigneeUserId!.Value)), ct);
        UserSummaryDto U(Guid id) => users.GetValueOrDefault(id) ?? new UserSummaryDto(id, "?", null);
        var role = members[userId];
        return new GroupChecklistDto(groupId, role == GroupRole.Leader, items.Count(i => i.IsDone),
            items.Select(i => new GroupChecklistItemDto(i.Id, i.Title, i.AssigneeUserId is { } a ? U(a) : null, i.IsDone, U(i.CreatedById),
                GroupCollaboration.CanManage(role, userId, i.CreatedById), DateTime.SpecifyKind(i.CreatedAt, DateTimeKind.Utc))).ToList());
    }

    // ---------- Discussion / notes (REST only, no realtime) ----------

    public const int DefaultMessagePage = 30;
    public const int MaxMessagePage = 50;

    public async Task<GroupMessagesDto> MessagesAsync(Guid userId, Guid groupId, string? cursor, int limit, CancellationToken ct)
    {
        var members = await MembersAsync(userId, groupId, ct);
        limit = limit <= 0 ? DefaultMessagePage : Math.Min(limit, MaxMessagePage);
        var after = Cursor.Decode(cursor);
        var query = db.GroupMessages.AsNoTracking().Where(m => m.GroupId == groupId);
        if (after is { } c) query = query.Where(m => m.CreatedAt < c.CreatedAt || (m.CreatedAt == c.CreatedAt && m.Id.CompareTo(c.Id) < 0));
        var rows = await query.OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id).Take(limit + 1).ToListAsync(ct);
        var hasMore = rows.Count > limit;
        if (hasMore) rows.RemoveAt(limit);
        var pinned = after is null
            ? await db.GroupMessages.AsNoTracking().Where(m => m.GroupId == groupId && m.IsPinned).OrderByDescending(m => m.CreatedAt).ToListAsync(ct)
            : [];
        var users = await PostQueries.UsersAsync(db, rows.Concat(pinned).Select(m => m.AuthorId), ct);
        var role = members[userId];
        return new GroupMessagesDto(role == GroupRole.Leader, pinned.Select(m => ToDto(m, userId, role, users)).ToList(),
            rows.Select(m => ToDto(m, userId, role, users)).ToList(), hasMore ? new Cursor(rows[^1].CreatedAt, rows[^1].Id).Encode() : null);
    }

    public async Task<GroupMessageDto> PostMessageAsync(Guid userId, Guid groupId, PostGroupMessageRequest request, CancellationToken ct)
    {
        var members = await MembersAsync(userId, groupId, ct);
        if (!GroupCollaboration.IsValidMessage(request.Content))
            throw AppException.Validation(new Dictionary<string, string[]> { ["content"] = [Messages.GroupMessageInvalid] });
        var message = new GroupMessage { GroupId = groupId, AuthorId = userId, Content = request.Content.Trim() };
        db.GroupMessages.Add(message);
        await db.SaveChangesAsync(ct);
        return ToDto(message, userId, members[userId], await PostQueries.UsersAsync(db, [userId], ct));
    }

    public async Task<GroupMessageDto> PinMessageAsync(Guid userId, Guid groupId, Guid messageId, PinGroupMessageRequest request, CancellationToken ct)
    {
        var members = await MembersAsync(userId, groupId, ct);
        var message = await MessageAsync(groupId, messageId, ct);
        if (!GroupCollaboration.CanPin(members[userId])) throw AppException.Forbidden("leader_only", Messages.GroupLeaderOnly);
        message.IsPinned = request.IsPinned;
        await db.SaveChangesAsync(ct);
        return ToDto(message, userId, members[userId], await PostQueries.UsersAsync(db, [message.AuthorId], ct));
    }

    public async Task DeleteMessageAsync(Guid userId, Guid groupId, Guid messageId, CancellationToken ct)
    {
        var members = await MembersAsync(userId, groupId, ct);
        var message = await MessageAsync(groupId, messageId, ct);
        if (!GroupCollaboration.CanManage(members[userId], userId, message.AuthorId))
            throw AppException.Forbidden("group_message_forbidden", Messages.GroupMessageDeleteNotAllowed);
        db.GroupMessages.Remove(message);
        await db.SaveChangesAsync(ct);
    }

    private async Task<GroupMessage> MessageAsync(Guid groupId, Guid messageId, CancellationToken ct) =>
        await db.GroupMessages.FirstOrDefaultAsync(m => m.Id == messageId && m.GroupId == groupId, ct)
        ?? throw AppException.NotFound(Messages.GroupMessageNotFound);

    private static GroupMessageDto ToDto(GroupMessage m, Guid viewer, GroupRole viewerRole, IReadOnlyDictionary<Guid, UserSummaryDto> users) =>
        new(m.Id, m.Content, users.GetValueOrDefault(m.AuthorId) ?? new UserSummaryDto(m.AuthorId, "?", null), m.IsPinned,
            GroupCollaboration.CanManage(viewerRole, viewer, m.AuthorId), DateTime.SpecifyKind(m.CreatedAt, DateTimeKind.Utc));

    // ---------- Shared ----------

    private Task<string> ActorAsync(Guid userId, CancellationToken ct) =>
        db.Users.Where(u => u.Id == userId).Select(u => u.FullName).FirstAsync(ct);

    /// <summary>Members and their role; not a member (or no such group): 404 "group not found".</summary>
    private async Task<Dictionary<Guid, GroupRole>> MembersAsync(Guid userId, Guid groupId, CancellationToken ct)
    {
        var members = await db.TripGroupMembers.AsNoTracking().Where(m => m.GroupId == groupId).ToDictionaryAsync(m => m.UserId, m => m.Role, ct);
        if (!members.ContainsKey(userId)) throw AppException.NotFound(Messages.GroupNotFound);
        return members;
    }
}

internal sealed class SaveMeetupRequestValidator : AbstractValidator<SaveMeetupRequest>
{
    public SaveMeetupRequestValidator(TimeProvider clock)
    {
        RuleFor(x => x.Title).NotEmpty().WithMessage(Messages.MeetupTitleRequired).MaximumLength(GroupCollaboration.MeetupTitleMaxLength);
        RuleFor(x => x.Note).MaximumLength(GroupCollaboration.MeetupNoteMaxLength);
        // A few minutes of slack so a pin set "now" is not rejected by a slow phone clock.
        RuleFor(x => x.At).Must(at =>
        {
            var now = clock.GetUtcNow().UtcDateTime;
            var utc = at.ToUniversalTime();
            return utc >= now.AddMinutes(-10) && utc <= now.AddYears(1);
        }).WithMessage(Messages.MeetupTimeInvalid);
    }
}

internal sealed class CreatePollRequestValidator : AbstractValidator<CreatePollRequest>
{
    public CreatePollRequestValidator()
    {
        RuleFor(x => x.Question).NotEmpty().WithMessage(Messages.PollQuestionRequired).MaximumLength(GroupPoll.QuestionMaxLength);
        RuleFor(x => x.Options).NotNull().WithMessage(Messages.PollOptionsInvalid)
            .Must(o => o is not null && GroupCollaboration.HasValidOptionCount(o)).WithMessage(Messages.PollOptionsInvalid);
        RuleForEach(x => x.Options).MaximumLength(GroupPollOption.TextMaxLength);
    }
}

internal sealed class VotePollRequestValidator : AbstractValidator<VotePollRequest>
{
    public VotePollRequestValidator() => RuleFor(x => x.OptionId).NotEmpty();
}

internal sealed class SaveChecklistItemRequestValidator : AbstractValidator<SaveChecklistItemRequest>
{
    public SaveChecklistItemRequestValidator() =>
        RuleFor(x => x.Title).NotEmpty().WithMessage(Messages.ChecklistTitleRequired).MaximumLength(GroupChecklistItem.TitleMaxLength);
}

internal sealed class PostGroupMessageRequestValidator : AbstractValidator<PostGroupMessageRequest>
{
    public PostGroupMessageRequestValidator() =>
        RuleFor(x => x.Content).Must(GroupCollaboration.IsValidMessage).WithMessage(Messages.GroupMessageInvalid);
}
