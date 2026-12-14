using System.Globalization;
using NetTopologySuite.Geometries;
using TourV.Domain.Common;

namespace TourV.Domain.Safety;

/// <summary>AT01: person to alert in an emergency: an app user (gets push + realtime) or only a phone number (SMS from the phone).</summary>
public class EmergencyContact : Entity
{
    public const int MaxPerUser = 5;

    public Guid UserId { get; set; }
    public Guid? ContactUserId { get; set; }
    public string? PhoneNumber { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Relation { get; set; }
}

/// <summary>
/// AT02 states. The app sends right after a 3-second hold (no countdown since 2026-12-04). "PendingOffline" lives only
/// in the app's local storage until the network is back. The server knows Active -> Acknowledged -> Resolved | Expired | Cancelled.
/// </summary>
public enum SosStatus : byte { Active = 0, Acknowledged = 1, Resolved = 2, Expired = 3, Cancelled = 4 }

public class SosEvent : Entity
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(60);
    public static readonly TimeSpan ReminderAfter = TimeSpan.FromMinutes(3);

    public Guid UserId { get; set; }
    public SosStatus Status { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? AcknowledgedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    public DateTime? ReminderSentAt { get; set; }
    /// <summary>The event was triggered while offline and sent later (time = when the user pressed SOS).</summary>
    public bool CreatedOffline { get; set; }
    public string Message { get; set; } = string.Empty;

    public bool IsOpen => Status is SosStatus.Active or SosStatus.Acknowledged;

    public static SosEvent Start(Guid userId, DateTime startedAt, bool offline) => new()
    {
        UserId = userId, Status = SosStatus.Active, StartedAt = startedAt, ExpiresAt = startedAt + Lifetime, CreatedOffline = offline,
    };

    public void Acknowledge(DateTime now)
    {
        if (Status != SosStatus.Active) return;
        Status = SosStatus.Acknowledged;
        AcknowledgedAt = now;
    }

    public void Close(SosStatus final, DateTime now)
    {
        if (!IsOpen) return;
        Status = final;
        EndedAt = now;
    }

    /// <summary>The 3-minute reminder is due when nobody acknowledged and it was not sent yet.</summary>
    public bool NeedsReminder(DateTime now) => Status == SosStatus.Active && ReminderSentAt is null && now - StartedAt >= ReminderAfter;
}

public class SosLocation : Entity
{
    public Guid SosEventId { get; set; }
    public Point Location { get; set; } = null!;
    public int? BatteryPercent { get; set; }
    public DateTime RecordedAt { get; set; }
    /// <summary>GPS was slow: last known position, RecordedAt says when it was measured.</summary>
    public bool IsLastKnown { get; set; }
}

public class SosAcknowledgement : IAuditable
{
    public Guid SosEventId { get; set; }
    public Guid UserId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public static class SosPolicy
{
    public const int LowBatteryPercent = 15;
    public const int NormalIntervalSeconds = 90;   // 1-2 minutes
    public const int LowBatteryIntervalSeconds = 300; // 5 minutes

    /// <summary>How often the app sends its position during an SOS.</summary>
    public static int NextIntervalSeconds(int? batteryPercent) =>
        batteryPercent is { } b && b < LowBatteryPercent ? LowBatteryIntervalSeconds : NormalIntervalSeconds;

    /// <summary>At most this many positions per sync request (60 minutes at one point a minute, with room to spare).</summary>
    public const int MaxSyncPoints = 120;

    /// <summary>
    /// SOS Offline (chốt 05/12/2026): positions the app saved while it had no network are sent later with the time they
    /// were measured. They are kept when measured during the SOS window: not more than 60 minutes before the event start
    /// (an offline SOS older than 60 minutes starts again when it reaches the server) and not in the future.
    /// </summary>
    public static bool AcceptsLatePoint(DateTime startedAtUtc, DateTime recordedAtUtc, DateTime nowUtc) =>
        recordedAtUtc >= startedAtUtc - SosEvent.Lifetime && recordedAtUtc <= nowUtc + TimeSpan.FromMinutes(2);

    /// <summary>Fixed template (no AI): name, time in Vietnam, map link, battery. Same text for SMS and push.</summary>
    public static string BuildMessage(string name, DateTime utc, double lat, double lng, int? batteryPercent, bool isLastKnown, DateTime? recordedAtUtc = null)
    {
        var inv = CultureInfo.InvariantCulture;
        var time = VietnamTime.ToLocal(utc).ToString("HH:mm dd/MM/yyyy", inv);
        var link = string.Create(inv, $"https://maps.google.com/?q={lat:F6},{lng:F6}");
        var text = $"[TourV SOS] {name} cần trợ giúp khẩn cấp lúc {time}. Vị trí: {link}";
        if (isLastKnown && recordedAtUtc is { } r)
            text += $" (vị trí đo lúc {VietnamTime.ToLocal(r).ToString("HH:mm", inv)})";
        if (batteryPercent is { } b) text += $". Pin: {b}%";
        return text + ".";
    }
}

public enum HotlineType : byte { National = 0, ProvinceTourism = 1, Other = 2 }

/// <summary>AT03: phone numbers come from this table (never hard-coded). Version bumps on every change (offline sync).</summary>
public class Hotline : LookupEntity
{
    /// <summary>The general emergency number the directory always keeps (chốt 04/12/2026); admins cannot hide it.</summary>
    public const string GeneralEmergencyNumber = "112";

    public string Name { get; set; } = string.Empty;
    public string Number { get; set; } = string.Empty;
    public HotlineType Type { get; set; }
    public int? ProvinceId { get; set; }
    public string? SourceUrl { get; set; }
    public DateTime? VerifiedAt { get; set; }
    public int DisplayOrder { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>QT05: numbers not re-checked for about 6 months are flagged in the admin site.</summary>
    public static readonly TimeSpan ReviewAfter = TimeSpan.FromDays(183);

    public bool NeedsReview(DateTime now) => VerifiedAt is null || now - VerifiedAt.Value > ReviewAfter;
}

public enum HotlineReportStatus : byte { Pending = 0, Fixed = 1, Dismissed = 2 }

/// <summary>QT05: a user reports a wrong number.</summary>
public class HotlineReport : Entity
{
    public int HotlineId { get; set; }
    public Guid UserId { get; set; }
    public string? Note { get; set; }
    public HotlineReportStatus Status { get; set; }
}

/// <summary>Single-row table: current version of the hotline directory.</summary>
public class HotlineVersion
{
    public int Id { get; set; } = 1;
    public int Version { get; set; } = 1;
    public DateTime UpdatedAt { get; set; }
}

public enum SafetyTimerStatus : byte { Active = 0, CheckedIn = 1, Overdue = 2, Cancelled = 3 }

/// <summary>
/// AT04 (P2) safety timer: "I am going hiking, back by 17:00". If the user has not confirmed "Tôi đã an toàn" when the time
/// is up they are reminded; <see cref="GraceMinutes"/> later their emergency contacts and group members are alerted with the
/// note and, only if the user chose to share it when starting, the position at that moment (no background tracking).
/// </summary>
public class SafetyTimer : Entity
{
    public const int NoteMaxLength = 300;
    public const int GraceMinutes = 15;
    public const int MinMinutes = 15;
    public const int MaxHours = 24;

    public Guid UserId { get; set; }
    public string Note { get; set; } = string.Empty;
    public DateTime DueAt { get; set; }
    public SafetyTimerStatus Status { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public DateTime? RemindedAt { get; set; }
    public DateTime? AlertedAt { get; set; }
    public DateTime? EndedAt { get; set; }

    public bool NeedsReminder(DateTime now) => Status == SafetyTimerStatus.Active && RemindedAt is null && now >= DueAt;
    public bool NeedsAlert(DateTime now) => Status == SafetyTimerStatus.Active && AlertedAt is null && now >= DueAt.AddMinutes(GraceMinutes);
}
