using TourV.Domain.Common;

namespace TourV.Domain.Trips;

public enum ItinerarySource : byte { Manual = 0, Ai = 1 }

/// <summary>ST05: day-by-day plan. Owned by a user, or shared by a trip group (NH02).</summary>
public class Itinerary : Entity
{
    public const int TitleMaxLength = 200;
    public const int MaxDays = 30;

    public Guid? OwnerId { get; set; }
    public Guid? GroupId { get; set; }
    public Guid CreatedById { get; set; }
    public string Title { get; set; } = string.Empty;
    public DateOnly StartDate { get; set; }
    public bool IsPublic { get; set; }
    public ItinerarySource Source { get; set; }
    public List<ItineraryDay> Days { get; set; } = [];
}

public class ItineraryDay : Entity
{
    public Guid ItineraryId { get; set; }
    /// <summary>1-based day number; the date is StartDate + DayNumber - 1.</summary>
    public int DayNumber { get; set; }
    public string? Note { get; set; }
    public List<ItineraryItem> Items { get; set; } = [];
}

public class ItineraryItem : Entity
{
    public const int NoteMaxLength = 500;
    public const int MaxPerDay = 30;

    public Guid DayId { get; set; }
    public Guid PlaceId { get; set; }
    public int Order { get; set; }
    public TimeOnly? PlannedTime { get; set; }
    /// <summary>Time spent at the place, used by the route optimiser (default 60 minutes).</summary>
    public int StayMinutes { get; set; } = 60;
    public string? Note { get; set; }
}

public enum GroupRole : byte { Member = 0, Leader = 1 }

/// <summary>NH01: trip group. Members join with an invite code that expires; the leader manages members.</summary>
public class TripGroup : Entity
{
    public const int NameMaxLength = 100;

    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    /// <summary>Destination province: its emergency contacts are downloaded for offline use (AT03).</summary>
    public int? ProvinceId { get; set; }
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    /// <summary>Meetup pin (decided 2026-12-13), set by the leader: where and when the group meets. Title null = no pin.</summary>
    public Guid? MeetupPlaceId { get; set; }
    public string? MeetupTitle { get; set; }
    public DateTime? MeetupAt { get; set; }
    public string? MeetupNote { get; set; }
    public List<TripGroupMember> Members { get; set; } = [];
}

public class TripGroupMember : IAuditable
{
    public Guid GroupId { get; set; }
    public Guid UserId { get; set; }
    public GroupRole Role { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class GroupInvite : Entity
{
    public const int CodeLength = 8;
    /// <summary>No 0/O, 1/I/L to avoid mistakes when typing the code.</summary>
    public const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    public Guid GroupId { get; set; }
    public string Code { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public Guid CreatedById { get; set; }
    public DateTime? RevokedAt { get; set; }
    public int UseCount { get; set; }

    public bool IsUsable(DateTime now) => RevokedAt is null && now < ExpiresAt;

    public static string NewCode()
    {
        Span<char> chars = stackalloc char[CodeLength];
        for (var i = 0; i < CodeLength; i++) chars[i] = Alphabet[System.Security.Cryptography.RandomNumberGenerator.GetInt32(Alphabet.Length)];
        return new string(chars);
    }
}

public enum GroupMemberInviteStatus : byte { Pending = 0, Accepted = 1, Declined = 2 }

/// <summary>
/// NH01 + XH10 (chốt 06/12/2026): the leader invites a friend; the friend becomes a member only after accepting.
/// One row per group and invitee: inviting again renews the same row.
/// </summary>
public class GroupMemberInvite : Entity
{
    /// <summary>Same validity as an invite code.</summary>
    public const int ValidHours = 72;

    public Guid GroupId { get; set; }
    public Guid InviterId { get; set; }
    public Guid InviteeId { get; set; }
    public GroupMemberInviteStatus Status { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? RespondedAt { get; set; }

    /// <summary>Waiting for an answer and not expired: it can be accepted or declined.</summary>
    public bool IsOpen(DateTime now) => Status == GroupMemberInviteStatus.Pending && now < ExpiresAt;

    /// <summary>A new invite, or a declined/expired/accepted one sent again: pending for <see cref="ValidHours"/> hours.</summary>
    public void Renew(Guid inviterId, DateTime now)
    {
        InviterId = inviterId;
        Status = GroupMemberInviteStatus.Pending;
        ExpiresAt = now.AddHours(ValidHours);
        RespondedAt = null;
    }

    public void Respond(bool accept, DateTime now)
    {
        Status = accept ? GroupMemberInviteStatus.Accepted : GroupMemberInviteStatus.Declined;
        RespondedAt = now;
    }
}
