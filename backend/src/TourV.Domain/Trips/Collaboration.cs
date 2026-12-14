using TourV.Domain.Common;

namespace TourV.Domain.Trips;

/// <summary>
/// Group collaboration (decided 2026-12-13): quick poll of a trip group. 2–6 options, one vote per member,
/// the vote can be changed until the poll is closed by its creator or the leader.
/// </summary>
public class GroupPoll : Entity
{
    public const int QuestionMaxLength = 200;

    public Guid GroupId { get; set; }
    public Guid CreatedById { get; set; }
    public string Question { get; set; } = string.Empty;
    public DateTime? ClosedAt { get; set; }
    public List<GroupPollOption> Options { get; set; } = [];
    public List<GroupPollVote> Votes { get; set; } = [];

    public bool IsClosed => ClosedAt is not null;
}

public class GroupPollOption
{
    public const int TextMaxLength = 100;

    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid PollId { get; set; }
    public string Text { get; set; } = string.Empty;
    public int Order { get; set; }
}

/// <summary>One row per (poll, member): changing the vote updates OptionId.</summary>
public class GroupPollVote : IAuditable
{
    public Guid PollId { get; set; }
    public Guid UserId { get; set; }
    public Guid OptionId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Group collaboration (decided 2026-12-13): shared checklist item ("mang lều", "đặt xe"…).</summary>
public class GroupChecklistItem : Entity
{
    public const int TitleMaxLength = 150;

    public Guid GroupId { get; set; }
    public Guid CreatedById { get; set; }
    public string Title { get; set; } = string.Empty;
    public Guid? AssigneeUserId { get; set; }
    public bool IsDone { get; set; }
}

/// <summary>Pure rules of the group collaboration features (meetup pin, polls, checklist). Unit tested.</summary>
public static class GroupCollaboration
{
    public const int MeetupTitleMaxLength = 100;
    public const int MeetupNoteMaxLength = 300;
    public const int MinPollOptions = 2;
    public const int MaxPollOptions = 6;

    /// <summary>Close a poll, edit or delete a checklist item: the member who created it or the leader.</summary>
    public static bool CanManage(GroupRole actorRole, Guid actorId, Guid createdById) =>
        actorRole == GroupRole.Leader || actorId == createdById;

    /// <summary>Pin or unpin a group message: the leader only.</summary>
    public static bool CanPin(GroupRole actorRole) => actorRole == GroupRole.Leader;

    /// <summary>Message content after trimming: 1–500 characters.</summary>
    public static bool IsValidMessage(string? content) =>
        content?.Trim() is { Length: > 0 and <= GroupMessage.ContentMaxLength };

    /// <summary>
    /// Assignee change of a checklist item. The leader assigns anyone (a member, checked by the caller) or nobody.
    /// A member can take an item that nobody has (or already has it), or give back an item they hold.
    /// </summary>
    public static bool CanAssign(GroupRole actorRole, Guid actorId, Guid? currentAssignee, Guid? newAssignee)
    {
        if (actorRole == GroupRole.Leader) return true;
        if (newAssignee == actorId) return currentAssignee is null || currentAssignee == actorId;
        return newAssignee is null && currentAssignee == actorId;
    }

    /// <summary>Trimmed, non-empty, distinct (case-insensitive) options; valid when there are 2–6 of them.</summary>
    public static IReadOnlyList<string> CleanOptions(IEnumerable<string?> options) =>
        options.Select(o => o?.Trim() ?? string.Empty).Where(o => o.Length > 0)
            .DistinctBy(o => o.ToLowerInvariant()).ToList();

    public static bool HasValidOptionCount(IEnumerable<string?> options)
    {
        var n = CleanOptions(options).Count;
        return n is >= MinPollOptions and <= MaxPollOptions;
    }

    /// <summary>
    /// Whole percentages that add up to 100 (largest remainder); all zero when nobody voted.
    /// Ties of the remainder go to the earlier option so the result is stable.
    /// </summary>
    public static IReadOnlyList<int> Percentages(IReadOnlyList<int> counts)
    {
        var total = counts.Sum();
        if (total == 0) return counts.Select(_ => 0).ToList();
        var exact = counts.Select(c => c * 100.0 / total).ToList();
        var result = exact.Select(e => (int)Math.Floor(e)).ToList();
        var left = 100 - result.Sum();
        foreach (var i in exact.Select((e, i) => (Frac: e - Math.Floor(e), i)).OrderByDescending(x => x.Frac).ThenBy(x => x.i)
                     .Take(left).Select(x => x.i))
            result[i]++;
        return result;
    }
}

/// <summary>
/// Group discussion / notes (decided 2026-12-13): a short message in the trip group, REST only (no realtime, no private messages).
/// The leader pins important notes; the author or the leader deletes a message.
/// </summary>
public class GroupMessage : Entity
{
    public const int ContentMaxLength = 500;

    public Guid GroupId { get; set; }
    public Guid AuthorId { get; set; }
    public string Content { get; set; } = string.Empty;
    public bool IsPinned { get; set; }
}
