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

/// <summary>AT04: duration from now (15 min to 24 h); the position is sent only when the user chooses to share it.</summary>
public sealed record StartSafetyTimerRequest(string Note, int DurationMinutes, double? Latitude, double? Longitude);

public sealed record ExtendSafetyTimerRequest(int Minutes);

public sealed record SafetyTimerDto(Guid Id, string Note, DateTime DueAt, SafetyTimerStatus Status, double? Latitude, double? Longitude,
    DateTime? RemindedAt, DateTime? AlertedAt, DateTime CreatedAt);

public interface ISafetyTimerService
{
    Task<SafetyTimerDto> StartAsync(Guid userId, StartSafetyTimerRequest request, CancellationToken ct);
    Task<SafetyTimerDto?> ActiveAsync(Guid userId, CancellationToken ct);
    Task<SafetyTimerDto> ExtendAsync(Guid userId, Guid id, ExtendSafetyTimerRequest request, CancellationToken ct);
    /// <summary>"Tôi đã an toàn": ends the timer; if contacts were already alerted they are told the user is safe.</summary>
    Task<SafetyTimerDto> CheckInAsync(Guid userId, Guid id, CancellationToken ct);
    Task<SafetyTimerDto> CancelAsync(Guid userId, Guid id, CancellationToken ct);
}

public sealed class SafetyTimerService(IAppDbContext db, INotificationService notifications, TimeProvider clock) : ISafetyTimerService
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<SafetyTimerDto> StartAsync(Guid userId, StartSafetyTimerRequest request, CancellationToken ct)
    {
        if (await db.SafetyTimers.AnyAsync(t => t.UserId == userId &&
                (t.Status == SafetyTimerStatus.Active || t.Status == SafetyTimerStatus.Overdue), ct))
            throw AppException.BadRequest("timer_active", Messages.SafetyTimerAlreadyActive);
        var timer = new SafetyTimer
        {
            UserId = userId, Note = request.Note.Trim(), DueAt = Now.AddMinutes(request.DurationMinutes), Status = SafetyTimerStatus.Active,
            Latitude = request.Latitude is null ? null : Math.Round(request.Latitude.Value, 5),
            Longitude = request.Longitude is null ? null : Math.Round(request.Longitude.Value, 5),
        };
        db.SafetyTimers.Add(timer);
        await db.SaveChangesAsync(ct);
        return ToDto(timer);
    }

    public async Task<SafetyTimerDto?> ActiveAsync(Guid userId, CancellationToken ct) =>
        await db.SafetyTimers.AsNoTracking()
            .Where(t => t.UserId == userId && (t.Status == SafetyTimerStatus.Active || t.Status == SafetyTimerStatus.Overdue))
            .OrderByDescending(t => t.CreatedAt).Select(t => ToDto(t)).FirstOrDefaultAsync(ct);

    public async Task<SafetyTimerDto> ExtendAsync(Guid userId, Guid id, ExtendSafetyTimerRequest request, CancellationToken ct)
    {
        var timer = await ActiveOfAsync(userId, id, ct);
        // later than now + minutes at least, so an overdue timer can be pushed back too
        var from = timer.DueAt > Now ? timer.DueAt : Now;
        if (from.AddMinutes(request.Minutes) > Now.AddHours(SafetyTimer.MaxHours))
            throw AppException.BadRequest("timer_too_long", Messages.SafetyTimerDuration(SafetyTimer.MinMinutes, SafetyTimer.MaxHours));
        timer.DueAt = from.AddMinutes(request.Minutes);
        timer.Status = SafetyTimerStatus.Active;
        timer.RemindedAt = null; // remind again at the new time
        timer.AlertedAt = null;
        await db.SaveChangesAsync(ct);
        return ToDto(timer);
    }

    public async Task<SafetyTimerDto> CheckInAsync(Guid userId, Guid id, CancellationToken ct)
    {
        var timer = await db.SafetyTimers.FirstOrDefaultAsync(t => t.Id == id && t.UserId == userId, ct)
                    ?? throw AppException.NotFound(Messages.SafetyTimerNotFound);
        if (timer.Status is SafetyTimerStatus.Active or SafetyTimerStatus.Overdue)
        {
            var wasAlerted = timer.AlertedAt is not null;
            timer.Status = SafetyTimerStatus.CheckedIn;
            timer.EndedAt = Now;
            await db.SaveChangesAsync(ct);
            if (wasAlerted)
            {
                var name = await db.Users.Where(u => u.Id == userId).Select(u => u.FullName).FirstAsync(ct);
                foreach (var r in await SosService.RecipientsAsync(db, userId, ct))
                    await notifications.NotifyAsync(new NotifyCommand(r, NotificationType.SafetyTimerSafe, Messages.SafetyTimerSafe(name), userId,
                        TargetId: timer.Id), ct);
            }
        }
        return ToDto(timer);
    }

    public async Task<SafetyTimerDto> CancelAsync(Guid userId, Guid id, CancellationToken ct)
    {
        var timer = await ActiveOfAsync(userId, id, ct);
        timer.Status = SafetyTimerStatus.Cancelled;
        timer.EndedAt = Now;
        await db.SaveChangesAsync(ct);
        return ToDto(timer);
    }

    private async Task<SafetyTimer> ActiveOfAsync(Guid userId, Guid id, CancellationToken ct) =>
        await db.SafetyTimers.FirstOrDefaultAsync(t => t.Id == id && t.UserId == userId && (t.Status == SafetyTimerStatus.Active || t.Status == SafetyTimerStatus.Overdue), ct)
        ?? throw AppException.NotFound(Messages.SafetyTimerNotFound);

    internal static SafetyTimerDto ToDto(SafetyTimer t) =>
        new(t.Id, t.Note, t.DueAt, t.Status, t.Latitude, t.Longitude, t.RemindedAt, t.AlertedAt, t.CreatedAt);
}

/// <summary>
/// AT04 job, every minute (Hangfire): reminds the user when the time is up, then alerts emergency contacts and group
/// members after the grace period. The alert text comes from a fixed template (no AI), like the SOS message.
/// </summary>
public sealed class SafetyTimerJobs(IAppDbContext db, INotificationService notifications, TimeProvider clock, ILogger<SafetyTimerJobs> logger)
{
    public async Task<int> ProcessAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var due = await db.SafetyTimers.Where(t => t.Status == SafetyTimerStatus.Active && t.DueAt <= now).ToListAsync(ct);
        var done = 0;
        foreach (var t in due)
        {
            if (t.NeedsAlert(now))
            {
                t.AlertedAt = now;
                t.Status = SafetyTimerStatus.Overdue;
                await db.SaveChangesAsync(ct);
                var name = await db.Users.Where(u => u.Id == t.UserId).Select(u => u.FullName).FirstAsync(ct);
                var text = Messages.SafetyTimerOverdue(name, t.Note, VietnamTime.ToLocal(t.DueAt).ToString("HH:mm dd/MM"),
                    t.Latitude is { } lat && t.Longitude is { } lng
                        ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"https://maps.google.com/?q={lat:0.00000},{lng:0.00000}")
                        : null);
                foreach (var r in await SosService.RecipientsAsync(db, t.UserId, ct))
                    await notifications.NotifyAsync(new NotifyCommand(r, NotificationType.SafetyTimerOverdue, text, t.UserId, TargetId: t.Id), ct);
                await notifications.NotifyAsync(new NotifyCommand(t.UserId, NotificationType.SafetyTimerOverdue, Messages.SafetyTimerOverdueSelf,
                    TargetId: t.Id), ct);
                logger.LogInformation("Safety timer {TimerId}: overdue, contacts alerted", t.Id);
                done++;
            }
            else if (t.NeedsReminder(now))
            {
                t.RemindedAt = now;
                await db.SaveChangesAsync(ct);
                await notifications.NotifyAsync(new NotifyCommand(t.UserId, NotificationType.SafetyTimerReminder,
                    Messages.SafetyTimerReminder(SafetyTimer.GraceMinutes), TargetId: t.Id), ct);
                done++;
            }
        }
        return done;
    }
}

internal sealed class StartSafetyTimerRequestValidator : AbstractValidator<StartSafetyTimerRequest>
{
    public StartSafetyTimerRequestValidator()
    {
        RuleFor(x => x.Note).NotEmpty().WithMessage(Messages.SafetyTimerNoteRequired).MaximumLength(SafetyTimer.NoteMaxLength);
        RuleFor(x => x.DurationMinutes).InclusiveBetween(SafetyTimer.MinMinutes, SafetyTimer.MaxHours * 60)
            .WithMessage(Messages.SafetyTimerDuration(SafetyTimer.MinMinutes, SafetyTimer.MaxHours));
        RuleFor(x => x).Must(x => (x.Latitude is null) == (x.Longitude is null)).WithName("latitude").WithMessage(Messages.CoordinatesPair);
        RuleFor(x => x).Must(x => x.Latitude is null || Geo.IsValidCoordinate(x.Latitude.Value, x.Longitude ?? 0))
            .WithName("latitude").WithMessage(Messages.CoordinatesInvalid);
    }
}

internal sealed class ExtendSafetyTimerRequestValidator : AbstractValidator<ExtendSafetyTimerRequest>
{
    public ExtendSafetyTimerRequestValidator() =>
        RuleFor(x => x.Minutes).InclusiveBetween(SafetyTimer.MinMinutes, SafetyTimer.MaxHours * 60)
            .WithMessage(Messages.SafetyTimerDuration(SafetyTimer.MinMinutes, SafetyTimer.MaxHours));
}
