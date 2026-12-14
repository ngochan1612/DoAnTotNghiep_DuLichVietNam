using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TourV.Application.Abstractions;
using TourV.Application.Common;
using TourV.Application.Social;
using TourV.Domain.Common;
using TourV.Domain.Safety;
using TourV.Domain.Social;

namespace TourV.Application.Safety;

public sealed record SosLocationRequest(double Latitude, double Longitude, int? BatteryPercent, DateTime? RecordedAt, bool IsLastKnown);

/// <summary>SOS Offline: positions saved on the phone without network (or lost while sending), sent together later.</summary>
public sealed record SyncSosLocationsRequest(IReadOnlyList<SosLocationRequest> Locations);

/// <summary>StartedAt is set when the event was triggered offline (PendingOffline in the app) and sent later.</summary>
public sealed record StartSosRequest(double Latitude, double Longitude, int? BatteryPercent, DateTime? RecordedAt, bool IsLastKnown, DateTime? StartedAt);

public sealed record SosLocationDto(double Latitude, double Longitude, int? BatteryPercent, DateTime RecordedAt, bool IsLastKnown);
/// <summary>SenderPhone: the sender's own number, only for the people alerted and only while the SOS is open ("Gọi lại").</summary>
public sealed record SosEventDto(
    Guid Id, UserSummaryDto User, SosStatus Status, DateTime StartedAt, DateTime ExpiresAt, DateTime? AcknowledgedAt, DateTime? EndedAt,
    string Message, SosLocationDto? LastLocation, IReadOnlyList<UserSummaryDto> AcknowledgedBy, int NextUpdateSeconds, bool AlreadyActive,
    string? SenderPhone = null);

/// <summary>Live SOS updates for the people alerted (SignalR hub /hubs/sos, event "sos").</summary>
public sealed record SosUpdate(Guid EventId, string Kind, SosStatus Status, Guid SenderId, string SenderName, SosLocationDto? Location, DateTime At);

public interface ISosRealtime
{
    Task SendAsync(IReadOnlyCollection<Guid> userIds, SosUpdate update, CancellationToken ct);
}

/// <summary>Background jobs (Hangfire): 3-minute reminder and 60-minute end of an SOS.</summary>
public interface ISosJobScheduler
{
    void ScheduleReminder(Guid eventId, TimeSpan delay);
    void ScheduleExpiry(Guid eventId, DateTime expiresAtUtc);
}

/// <summary>
/// AT02 SOS. Countdown and offline storage live in the app. The server stores the event, alerts emergency contacts
/// that use TourV and members of the user's trip groups (push + realtime), reminds the sender to call 112 when nobody
/// acknowledged after 3 minutes and ends the event after 60 minutes. Only one open SOS per user.
/// </summary>
public interface ISosService
{
    Task<SosEventDto> StartAsync(Guid userId, StartSosRequest request, CancellationToken ct);
    Task<SosEventDto> AddLocationAsync(Guid userId, Guid eventId, SosLocationRequest request, CancellationToken ct);
    Task<SosEventDto> SyncLocationsAsync(Guid userId, Guid eventId, SyncSosLocationsRequest request, CancellationToken ct);
    Task<SosEventDto> AcknowledgeAsync(Guid userId, Guid eventId, CancellationToken ct);
    Task<SosEventDto> ResolveAsync(Guid userId, Guid eventId, CancellationToken ct);
    Task<SosEventDto> CancelAsync(Guid userId, Guid eventId, CancellationToken ct);
    Task<SosEventDto> GetAsync(Guid userId, Guid eventId, CancellationToken ct);
    Task<SosEventDto?> ActiveAsync(Guid userId, CancellationToken ct);
    Task<IReadOnlyList<SosEventDto>> IncomingAsync(Guid userId, CancellationToken ct);
    Task<IReadOnlyList<SosLocationDto>> LocationsAsync(Guid userId, Guid eventId, CancellationToken ct);
}

public sealed class SosService(
    IAppDbContext db, INotificationService notifications, ISosRealtime realtime, ISosJobScheduler jobs, TimeProvider clock,
    ILogger<SosService> logger) : ISosService
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    /// <summary>Normalize request timestamps to UTC before any comparison (Local -> UTC, Unspecified treated as UTC).</summary>
    private static DateTime NormalizeUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };

    /// <summary>People alerted: emergency contacts who use TourV + members of every trip group of the sender.</summary>
    internal static async Task<List<Guid>> RecipientsAsync(IAppDbContext db, Guid userId, CancellationToken ct)
    {
        var contacts = await db.EmergencyContacts.Where(c => c.UserId == userId && c.ContactUserId != null)
            .Select(c => c.ContactUserId!.Value).ToListAsync(ct);
        var groupIds = db.TripGroupMembers.Where(m => m.UserId == userId).Select(m => m.GroupId);
        var members = await db.TripGroupMembers.Where(m => groupIds.Contains(m.GroupId) && m.UserId != userId).Select(m => m.UserId).ToListAsync(ct);
        var blocked = await db.UserBlocks.Where(b => b.BlockerId == userId || b.BlockedId == userId)
            .Select(b => b.BlockerId == userId ? b.BlockedId : b.BlockerId).ToHashSetAsync(ct);
        var candidateIds = contacts.Concat(members).Where(id => !blocked.Contains(id)).Distinct().ToList();
        if (candidateIds.Count == 0) return [];
        return await db.Users.AsNoTracking().Where(u => candidateIds.Contains(u.Id) && !u.IsDeleted).Select(u => u.Id).ToListAsync(ct);
    }

    public async Task<SosEventDto> StartAsync(Guid userId, StartSosRequest request, CancellationToken ct)
    {
        var now = Now;
        // Business rule: no new event while one is open. Auto-expire stale open events if Hangfire hasn't swept them yet.
        var openEvents = await db.SosEvents
            .Where(e => e.UserId == userId && (e.Status == SosStatus.Active || e.Status == SosStatus.Acknowledged))
            .ToListAsync(ct);
        SosEvent? activeOpen = null;
        var expiredAny = false;
        foreach (var e in openEvents)
        {
            if (e.ExpiresAt <= now)
            {
                e.Close(SosStatus.Expired, now);
                expiredAny = true;
            }
            else
            {
                activeOpen ??= e;
            }
        }
        if (expiredAny) await db.SaveChangesAsync(ct);
        if (activeOpen is not null) return await DtoAsync(activeOpen, userId, ct) with { AlreadyActive = true };

        var startedAt = request.StartedAt is { } rawStart
            && NormalizeUtc(rawStart) is var startUtc
            && startUtc < now && now - startUtc < SosEvent.Lifetime
            ? startUtc
            : now;
        var sos = SosEvent.Start(userId, startedAt, offline: request.StartedAt is not null);
        var recordedAt = request.RecordedAt is { } rawRec ? NormalizeUtc(rawRec) : startedAt;
        var user = await db.Users.AsNoTracking().FirstAsync(u => u.Id == userId, ct);
        sos.Message = SosPolicy.BuildMessage(user.FullName, startedAt, request.Latitude, request.Longitude, request.BatteryPercent,
            request.IsLastKnown, recordedAt);
        db.SosEvents.Add(sos);
        db.SosLocations.Add(new SosLocation
        {
            SosEventId = sos.Id, Location = Geo.Point(request.Latitude, request.Longitude), BatteryPercent = request.BatteryPercent,
            RecordedAt = recordedAt, IsLastKnown = request.IsLastKnown,
        });
        await db.SaveChangesAsync(ct);

        jobs.ScheduleReminder(sos.Id, SosEvent.ReminderAfter);
        jobs.ScheduleExpiry(sos.Id, sos.ExpiresAt);

        var recipients = await RecipientsAsync(db, userId, ct);
        foreach (var r in recipients)
            await notifications.NotifyAsync(new NotifyCommand(r, NotificationType.SosAlert, sos.Message, userId, TargetId: sos.Id), ct);
        await realtime.SendAsync(recipients, Update(sos, "started", user.FullName,
            new SosLocationDto(request.Latitude, request.Longitude, request.BatteryPercent, recordedAt, request.IsLastKnown)), ct);
        logger.LogInformation("SOS {EventId} started, {Recipients} people alerted", sos.Id, recipients.Count);
        return await DtoAsync(sos, userId, ct);
    }

    public async Task<SosEventDto> AddLocationAsync(Guid userId, Guid eventId, SosLocationRequest request, CancellationToken ct)
    {
        var sos = await OwnOpenAsync(userId, eventId, ct);
        var location = new SosLocation
        {
            SosEventId = sos.Id, Location = Geo.Point(request.Latitude, request.Longitude), BatteryPercent = request.BatteryPercent,
            RecordedAt = request.RecordedAt is { } rawRec ? NormalizeUtc(rawRec) : Now, IsLastKnown = request.IsLastKnown,
        };
        db.SosLocations.Add(location);
        await db.SaveChangesAsync(ct);
        var name = await db.Users.Where(u => u.Id == userId).Select(u => u.FullName).FirstAsync(ct);
        await realtime.SendAsync(await RecipientsAsync(db, userId, ct), Update(sos, "location", name,
            new SosLocationDto(request.Latitude, request.Longitude, request.BatteryPercent, location.RecordedAt, request.IsLastKnown)), ct);
        return await DtoAsync(sos, userId, ct);
    }

    /// <summary>
    /// SOS Offline (chốt 05/12/2026): store the positions measured while the phone had no network, with their own time.
    /// Points outside the SOS window and points already stored (same second, e.g. a retried request) are skipped; the
    /// people alerted get the newest one.
    /// </summary>
    public async Task<SosEventDto> SyncLocationsAsync(Guid userId, Guid eventId, SyncSosLocationsRequest request, CancellationToken ct)
    {
        var sos = await OwnOpenAsync(userId, eventId, ct);
        var now = Now;
        static long Second(DateTime t) => t.Ticks / TimeSpan.TicksPerSecond;
        var existingTimes = await db.SosLocations.Where(l => l.SosEventId == sos.Id).Select(l => l.RecordedAt).ToListAsync(ct);
        var maxExisting = existingTimes.Count > 0 ? existingTimes.Max() : DateTime.MinValue;
        var known = existingTimes.Select(Second).ToHashSet();
        var added = new List<SosLocation>();
        foreach (var p in request.Locations.Where(p => p.RecordedAt is not null).OrderBy(p => NormalizeUtc(p.RecordedAt!.Value)))
        {
            var at = NormalizeUtc(p.RecordedAt!.Value);
            if (!SosPolicy.AcceptsLatePoint(sos.StartedAt, at, now) || !known.Add(Second(at))) continue;
            var location = new SosLocation
            {
                SosEventId = sos.Id, Location = Geo.Point(p.Latitude, p.Longitude), BatteryPercent = p.BatteryPercent,
                RecordedAt = at, IsLastKnown = p.IsLastKnown,
            };
            db.SosLocations.Add(location);
            added.Add(location);
        }
        if (added.Count > 0)
        {
            await db.SaveChangesAsync(ct);
            var newest = added[^1];
            if (newest.RecordedAt > maxExisting)
            {
                var name = await db.Users.Where(u => u.Id == userId).Select(u => u.FullName).FirstAsync(ct);
                await realtime.SendAsync(await RecipientsAsync(db, userId, ct), Update(sos, "location", name,
                    new SosLocationDto(newest.Location.Y, newest.Location.X, newest.BatteryPercent, newest.RecordedAt, newest.IsLastKnown)), ct);
            }
        }
        logger.LogInformation("SOS {EventId}: {Added}/{Sent} saved positions synced", sos.Id, added.Count, request.Locations.Count);
        return await DtoAsync(sos, userId, ct);
    }

    /// <summary>"Đã thấy": a person alerted confirms they saw the SOS.</summary>
    public async Task<SosEventDto> AcknowledgeAsync(Guid userId, Guid eventId, CancellationToken ct)
    {
        var sos = await db.SosEvents.FirstOrDefaultAsync(e => e.Id == eventId, ct) ?? throw AppException.NotFound(Messages.SosNotFound);
        var recipients = await RecipientsAsync(db, sos.UserId, ct);
        if (!recipients.Contains(userId)) throw AppException.NotFound(Messages.SosNotFound);
        var now = Now;
        if (!sos.IsOpen) throw AppException.BadRequest("sos_closed", Messages.SosClosed);
        if (sos.ExpiresAt <= now)
        {
            sos.Close(SosStatus.Expired, now);
            await db.SaveChangesAsync(ct);
            throw AppException.BadRequest("sos_closed", Messages.SosClosed);
        }

        if (!await db.SosAcknowledgements.AnyAsync(a => a.SosEventId == eventId && a.UserId == userId, ct))
            db.SosAcknowledgements.Add(new SosAcknowledgement { SosEventId = eventId, UserId = userId });
        sos.Acknowledge(Now);
        await db.SaveChangesAsync(ct);

        var name = await db.Users.Where(u => u.Id == userId).Select(u => u.FullName).FirstAsync(ct);
        await notifications.NotifyAsync(new NotifyCommand(sos.UserId, NotificationType.SosAcknowledged, Messages.NotifySosAcknowledged(name),
            userId, TargetId: sos.Id), ct);
        var senderName = await db.Users.Where(u => u.Id == sos.UserId).Select(u => u.FullName).FirstAsync(ct);
        await realtime.SendAsync([.. recipients, sos.UserId], Update(sos, "acknowledged", senderName, null), ct);
        return await DtoAsync(sos, userId, ct);
    }

    /// <summary>"Tôi đã an toàn".</summary>
    public Task<SosEventDto> ResolveAsync(Guid userId, Guid eventId, CancellationToken ct) => CloseAsync(userId, eventId, SosStatus.Resolved, ct);

    public Task<SosEventDto> CancelAsync(Guid userId, Guid eventId, CancellationToken ct) => CloseAsync(userId, eventId, SosStatus.Cancelled, ct);

    private async Task<SosEventDto> CloseAsync(Guid userId, Guid eventId, SosStatus final, CancellationToken ct)
    {
        var sos = await OwnOpenAsync(userId, eventId, ct);
        sos.Close(final, Now);
        await db.SaveChangesAsync(ct);
        var name = await db.Users.Where(u => u.Id == userId).Select(u => u.FullName).FirstAsync(ct);
        var recipients = await RecipientsAsync(db, userId, ct);
        foreach (var r in recipients)
            await notifications.NotifyAsync(new NotifyCommand(r, NotificationType.SosResolved, Messages.NotifySosResolved(name), userId, TargetId: sos.Id), ct);
        await realtime.SendAsync(recipients, Update(sos, final == SosStatus.Resolved ? "resolved" : "cancelled", name, null), ct);
        return await DtoAsync(sos, userId, ct);
    }

    public async Task<SosEventDto> GetAsync(Guid userId, Guid eventId, CancellationToken ct)
    {
        var sos = await VisibleAsync(userId, eventId, ct);
        return await DtoAsync(sos, userId, ct);
    }

    public async Task<SosEventDto?> ActiveAsync(Guid userId, CancellationToken ct)
    {
        var now = Now;
        var sos = await db.SosEvents.AsNoTracking().FirstOrDefaultAsync(e => e.UserId == userId &&
            (e.Status == SosStatus.Active || e.Status == SosStatus.Acknowledged) && e.ExpiresAt > now, ct);
        return sos is null ? null : await DtoAsync(sos, userId, ct);
    }

    /// <summary>Open SOS events of people who chose me as emergency contact or share a trip group with me.</summary>
    public async Task<IReadOnlyList<SosEventDto>> IncomingAsync(Guid userId, CancellationToken ct)
    {
        var now = Now;
        var contactOf = db.EmergencyContacts.Where(c => c.ContactUserId == userId).Select(c => c.UserId);
        var myGroups = db.TripGroupMembers.Where(m => m.UserId == userId).Select(m => m.GroupId);
        var groupMates = db.TripGroupMembers.Where(m => myGroups.Contains(m.GroupId) && m.UserId != userId).Select(m => m.UserId);
        var events = await db.SosEvents.AsNoTracking()
            .Where(e => (e.Status == SosStatus.Active || e.Status == SosStatus.Acknowledged) && e.ExpiresAt > now && (contactOf.Contains(e.UserId) || groupMates.Contains(e.UserId)))
            .OrderByDescending(e => e.StartedAt).ToListAsync(ct);
        var list = new List<SosEventDto>();
        foreach (var e in events) list.Add(await DtoAsync(e, userId, ct));
        return list;
    }

    public async Task<IReadOnlyList<SosLocationDto>> LocationsAsync(Guid userId, Guid eventId, CancellationToken ct)
    {
        await VisibleAsync(userId, eventId, ct);
        return await db.SosLocations.AsNoTracking().Where(l => l.SosEventId == eventId).OrderBy(l => l.RecordedAt)
            .Select(l => new SosLocationDto(l.Location.Y, l.Location.X, l.BatteryPercent, l.RecordedAt, l.IsLastKnown)).ToListAsync(ct);
    }

    /// <summary>Only the sender and the people alerted see an SOS (and its locations); admins never do.</summary>
    private async Task<SosEvent> VisibleAsync(Guid userId, Guid eventId, CancellationToken ct)
    {
        var sos = await db.SosEvents.AsNoTracking().FirstOrDefaultAsync(e => e.Id == eventId, ct) ?? throw AppException.NotFound(Messages.SosNotFound);
        if (sos.UserId != userId && !(await RecipientsAsync(db, sos.UserId, ct)).Contains(userId))
            throw AppException.NotFound(Messages.SosNotFound);
        return sos;
    }

    private async Task<SosEvent> OwnOpenAsync(Guid userId, Guid eventId, CancellationToken ct)
    {
        var sos = await db.SosEvents.FirstOrDefaultAsync(e => e.Id == eventId && e.UserId == userId, ct)
                  ?? throw AppException.NotFound(Messages.SosNotFound);
        var now = Now;
        if (!sos.IsOpen) throw AppException.BadRequest("sos_closed", Messages.SosClosed);
        if (sos.ExpiresAt <= now)
        {
            sos.Close(SosStatus.Expired, now);
            await db.SaveChangesAsync(ct);
            throw AppException.BadRequest("sos_closed", Messages.SosClosed);
        }
        return sos;
    }

    private async Task<SosEventDto> DtoAsync(SosEvent e, Guid viewer, CancellationToken ct)
    {
        var last = await db.SosLocations.AsNoTracking().Where(l => l.SosEventId == e.Id).OrderByDescending(l => l.RecordedAt)
            .Select(l => new SosLocationDto(l.Location.Y, l.Location.X, l.BatteryPercent, l.RecordedAt, l.IsLastKnown)).FirstOrDefaultAsync(ct);
        var ackIds = await db.SosAcknowledgements.Where(a => a.SosEventId == e.Id).Select(a => a.UserId).ToListAsync(ct);
        var users = await PostQueries.UsersAsync(db, ackIds.Append(e.UserId), ct);
        var phone = viewer != e.UserId && e.IsOpen && Now < e.ExpiresAt
            ? await db.Users.Where(u => u.Id == e.UserId && !u.IsDeleted).Select(u => u.PhoneNumber).FirstOrDefaultAsync(ct)
            : null;
        return new SosEventDto(e.Id, users[e.UserId], e.Status, e.StartedAt, e.ExpiresAt, e.AcknowledgedAt, e.EndedAt, e.Message, last,
            ackIds.Where(users.ContainsKey).Select(id => users[id]).ToList(), SosPolicy.NextIntervalSeconds(last?.BatteryPercent), false, phone);
    }

    private static SosUpdate Update(SosEvent e, string kind, string senderName, SosLocationDto? location) =>
        new(e.Id, kind, e.Status, e.UserId, senderName, location, DateTime.UtcNow);
}

/// <summary>Hangfire jobs (also callable directly from tests).</summary>
public sealed class SosJobs(IAppDbContext db, INotificationService notifications, ISosRealtime realtime, TimeProvider clock, ILogger<SosJobs> logger)
{
    /// <summary>After 3 minutes without "Đã thấy": remind the sender to call 112.</summary>
    public async Task RemindAsync(Guid eventId, CancellationToken ct)
    {
        var sos = await db.SosEvents.FirstOrDefaultAsync(e => e.Id == eventId, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        if (sos is null || !sos.NeedsReminder(now)) return;
        sos.ReminderSentAt = now;
        await db.SaveChangesAsync(ct);
        await notifications.NotifyAsync(new NotifyCommand(sos.UserId, NotificationType.SosAlert, Messages.SosReminder, TargetId: sos.Id), ct);
        logger.LogInformation("SOS {EventId}: reminder to call 112 sent", eventId);
    }

    /// <summary>60 minutes after the start: the event ends by itself.</summary>
    public async Task ExpireAsync(Guid eventId, CancellationToken ct)
    {
        var sos = await db.SosEvents.FirstOrDefaultAsync(e => e.Id == eventId, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        if (sos is null || !sos.IsOpen || now < sos.ExpiresAt) return;
        sos.Close(SosStatus.Expired, now);
        await db.SaveChangesAsync(ct);
        await notifications.NotifyAsync(new NotifyCommand(sos.UserId, NotificationType.SosResolved, Messages.SosExpired, TargetId: sos.Id), ct);
        var name = await db.Users.Where(u => u.Id == sos.UserId).Select(u => u.FullName).FirstAsync(ct);
        await realtime.SendAsync(await SosService.RecipientsAsync(db, sos.UserId, ct),
            new SosUpdate(sos.Id, "expired", sos.Status, sos.UserId, name, null, now), ct);
    }

    /// <summary>Safety net (recurring): expire every open event past its end time.</summary>
    public async Task ExpireStaleAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var ids = await db.SosEvents.Where(e => (e.Status == SosStatus.Active || e.Status == SosStatus.Acknowledged) && e.ExpiresAt <= now)
            .Select(e => e.Id).ToListAsync(ct);
        foreach (var id in ids) await ExpireAsync(id, ct);
    }
}

internal sealed class StartSosRequestValidator : AbstractValidator<StartSosRequest>
{
    public StartSosRequestValidator()
    {
        RuleFor(x => x).Must(x => Geo.IsValidCoordinate(x.Latitude, x.Longitude)).WithName("latitude").WithMessage(Messages.CoordinatesInvalid);
        RuleFor(x => x.BatteryPercent).InclusiveBetween(0, 100).When(x => x.BatteryPercent.HasValue);
    }
}

internal sealed class SosLocationRequestValidator : AbstractValidator<SosLocationRequest>
{
    public SosLocationRequestValidator()
    {
        RuleFor(x => x).Must(x => Geo.IsValidCoordinate(x.Latitude, x.Longitude)).WithName("latitude").WithMessage(Messages.CoordinatesInvalid);
        RuleFor(x => x.BatteryPercent).InclusiveBetween(0, 100).When(x => x.BatteryPercent.HasValue);
    }
}

internal sealed class SyncSosLocationsRequestValidator : AbstractValidator<SyncSosLocationsRequest>
{
    public SyncSosLocationsRequestValidator()
    {
        RuleFor(x => x.Locations).NotEmpty()
            .Must(l => l.Count <= SosPolicy.MaxSyncPoints).WithMessage(Messages.SosSyncTooMany(SosPolicy.MaxSyncPoints));
        RuleForEach(x => x.Locations).SetValidator(new SosLocationRequestValidator());
        RuleForEach(x => x.Locations).Must(p => p.RecordedAt is not null).WithMessage(Messages.SosRecordedAtRequired);
    }
}
