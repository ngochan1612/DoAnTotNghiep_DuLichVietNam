using System.Diagnostics;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TourV.Application.Abstractions;
using TourV.Application.Common;
using TourV.Application.Social;
using TourV.Application.Users;
using TourV.Domain.Places;
using TourV.Domain.Social;
using TourV.Domain.Trips;

namespace TourV.Application.Itineraries;

public sealed record ItineraryPlaceDto(Guid Id, string Name, string CategoryName, string? ProvinceName, string? ThumbnailUrl,
    double Latitude, double Longitude, string? OpeningHoursText, bool IsOutdoor, int? ProvinceId = null);

public sealed record ItineraryItemDto(Guid Id, ItineraryPlaceDto Place, int Order, TimeOnly? PlannedTime, int StayMinutes, string? Note);
public sealed record ItineraryDayDto(Guid Id, int DayNumber, DateOnly Date, string? Note, IReadOnlyList<ItineraryItemDto> Items);
public sealed record ItineraryDto(Guid Id, string Title, DateOnly StartDate, bool IsPublic, ItinerarySource Source, Guid? GroupId,
    string? GroupName, bool CanEdit, IReadOnlyList<ItineraryDayDto> Days, DateTime UpdatedAt);
public sealed record ItinerarySummaryDto(Guid Id, string Title, DateOnly StartDate, int DayCount, int PlaceCount, Guid? GroupId,
    string? GroupName, ItinerarySource Source, bool IsPublic, DateTime UpdatedAt);

public sealed record CreateItineraryRequest(string Title, DateOnly StartDate, int DayCount, Guid? GroupId, bool IsPublic);
public sealed record UpdateItineraryRequest(string Title, DateOnly StartDate, bool IsPublic);
public sealed record AddItemRequest(Guid PlaceId, TimeOnly? PlannedTime, int? StayMinutes, string? Note);
public sealed record UpdateItemRequest(TimeOnly? PlannedTime, int StayMinutes, string? Note, Guid? DayId);
public sealed record ReorderRequest(IReadOnlyList<Guid> ItemIds);
public sealed record OptimizeRequest(Guid DayId, double? StartLatitude, double? StartLongitude, TimeOnly? StartTime, bool Apply);

/// <summary>Copy of an itinerary I can see (P2 "sao chép lịch trình"): my own, private, on the start date I choose.</summary>
public sealed record CopyItineraryRequest(DateOnly? StartDate, string? Title);

public sealed record OptimizedStopDto(Guid ItemId, string PlaceName, TimeOnly Arrival, TimeOnly Departure, double TravelKm, int WaitMinutes, bool OpeningHoursOk);
public sealed record OptimizeResultDto(Guid DayId, IReadOnlyList<Guid> Order, IReadOnlyList<OptimizedStopDto> Schedule, double KmBefore,
    double KmAfter, double KmSaved, double SavedPercent, IReadOnlyList<string> Warnings, string Method, bool Applied);

/// <summary>A day of a plan created elsewhere (AI02 draft).</summary>
public sealed record NewDayItems(IReadOnlyList<AddItemRequest> Items, string? Note);

/// <summary>ST05 itineraries (personal or shared by a trip group, NH02) and route optimisation.</summary>
public interface IItineraryService
{
    Task<IReadOnlyList<ItinerarySummaryDto>> ListAsync(Guid userId, CancellationToken ct);
    Task<ItineraryDto> GetAsync(Guid userId, Guid id, CancellationToken ct);
    Task<ItineraryDto> CreateAsync(Guid userId, CreateItineraryRequest request, CancellationToken ct);
    Task<ItineraryDto> CreateWithDaysAsync(Guid userId, string title, DateOnly startDate, Guid? groupId, ItinerarySource source,
        IReadOnlyList<NewDayItems> days, CancellationToken ct);
    Task<ItineraryDto> UpdateAsync(Guid userId, Guid id, UpdateItineraryRequest request, CancellationToken ct);
    Task DeleteAsync(Guid userId, Guid id, CancellationToken ct);
    Task<ItineraryDto> AddDayAsync(Guid userId, Guid id, CancellationToken ct);
    Task<ItineraryDto> DeleteDayAsync(Guid userId, Guid id, Guid dayId, CancellationToken ct);
    Task<ItineraryDto> AddItemAsync(Guid userId, Guid id, Guid dayId, AddItemRequest request, CancellationToken ct);
    Task<ItineraryDto> UpdateItemAsync(Guid userId, Guid id, Guid itemId, UpdateItemRequest request, CancellationToken ct);
    Task<ItineraryDto> DeleteItemAsync(Guid userId, Guid id, Guid itemId, CancellationToken ct);
    Task<ItineraryDto> ReorderAsync(Guid userId, Guid id, Guid dayId, ReorderRequest request, CancellationToken ct);
    Task<OptimizeResultDto> OptimizeAsync(Guid userId, Guid id, OptimizeRequest request, CancellationToken ct);
    Task<ItineraryDto> CopyAsync(Guid userId, Guid id, CopyItineraryRequest request, CancellationToken ct);
    /// <summary>ST06: personal itineraries shown on a profile: the public ones, or all of them for their owner.</summary>
    Task<IReadOnlyList<ItinerarySummaryDto>> OfUserAsync(Guid ownerId, Guid? viewer, CancellationToken ct);
}

public sealed class ItineraryService(IAppDbContext db, INotificationService notifications, ILogger<ItineraryService> logger) : IItineraryService
{
    private static readonly TimeOnly DefaultStart = new(8, 0);

    private IQueryable<Guid> MyGroups(Guid userId) => db.TripGroupMembers.Where(m => m.UserId == userId).Select(m => m.GroupId);

    public async Task<IReadOnlyList<ItinerarySummaryDto>> ListAsync(Guid userId, CancellationToken ct)
    {
        var groups = MyGroups(userId);
        return await db.Itineraries.AsNoTracking()
            .Where(i => i.OwnerId == userId || (i.GroupId != null && groups.Contains(i.GroupId.Value)))
            .OrderByDescending(i => i.UpdatedAt)
            .Select(i => new ItinerarySummaryDto(i.Id, i.Title, i.StartDate, i.Days.Count, i.Days.SelectMany(d => d.Items).Count(),
                i.GroupId, db.TripGroups.Where(g => g.Id == i.GroupId).Select(g => g.Name).FirstOrDefault(), i.Source, i.IsPublic, i.UpdatedAt))
            .ToListAsync(ct);
    }

    public async Task<ItineraryDto> GetAsync(Guid userId, Guid id, CancellationToken ct)
    {
        var it = await db.Itineraries.AsNoTracking().Include(i => i.Days).ThenInclude(d => d.Items)
                     .FirstOrDefaultAsync(i => i.Id == id, ct)
                 ?? throw AppException.NotFound(Messages.ItineraryNotFound);
        var canEdit = await CanEditAsync(it, userId, ct);
        if (!canEdit && !it.IsPublic) throw AppException.NotFound(Messages.ItineraryNotFound);
        // XH09: a public itinerary is hidden from users who blocked its owner or were blocked by them.
        if (!canEdit && it.OwnerId is { } owner && await TourV.Application.Social.PostQueries.BlockedWith(db, userId).ContainsAsync(owner, ct))
            throw AppException.NotFound(Messages.ItineraryNotFound);

        var placeIds = it.Days.SelectMany(d => d.Items).Select(i => i.PlaceId).Distinct().ToList();
        var places = await db.Places.IgnoreQueryFilters().AsNoTracking().Where(p => placeIds.Contains(p.Id))
            .Select(p => new ItineraryPlaceDto(p.Id, p.Name, p.Category.Name, p.Province != null ? p.Province.Name : null,
                p.CoverImageUrl, p.Location.Y, p.Location.X, p.OpeningHoursText, p.IsOutdoor,
                p.ProvinceId))
            .ToDictionaryAsync(p => p.Id, ct);
        var groupName = it.GroupId is { } gid ? await db.TripGroups.Where(g => g.Id == gid).Select(g => g.Name).FirstOrDefaultAsync(ct) : null;

        var days = it.Days.OrderBy(d => d.DayNumber).Select(d => new ItineraryDayDto(d.Id, d.DayNumber, it.StartDate.AddDays(d.DayNumber - 1), d.Note,
            d.Items.OrderBy(x => x.Order).Where(x => places.ContainsKey(x.PlaceId))
                .Select(x => new ItineraryItemDto(x.Id, places[x.PlaceId], x.Order, x.PlannedTime, x.StayMinutes, x.Note)).ToList())).ToList();
        return new ItineraryDto(it.Id, it.Title, it.StartDate, it.IsPublic, it.Source, it.GroupId, groupName, canEdit, days, it.UpdatedAt);
    }

    public async Task<ItineraryDto> CreateAsync(Guid userId, CreateItineraryRequest request, CancellationToken ct) =>
        await CreateWithDaysAsync(userId, request.Title, request.StartDate, request.GroupId, ItinerarySource.Manual,
            Enumerable.Range(0, request.DayCount).Select(_ => new NewDayItems([], null)).ToList(), ct, request.IsPublic);

    public Task<ItineraryDto> CreateWithDaysAsync(Guid userId, string title, DateOnly startDate, Guid? groupId, ItinerarySource source,
        IReadOnlyList<NewDayItems> days, CancellationToken ct) =>
        CreateWithDaysAsync(userId, title, startDate, groupId, source, days, ct, false);

    private async Task<ItineraryDto> CreateWithDaysAsync(Guid userId, string title, DateOnly startDate, Guid? groupId, ItinerarySource source,
        IReadOnlyList<NewDayItems> days, CancellationToken ct, bool isPublic)
    {
        if (groupId is { } g && !await db.TripGroupMembers.AnyAsync(m => m.GroupId == g && m.UserId == userId, ct))
            throw AppException.Forbidden("group_member_only", Messages.GroupMemberOnly);
        var placeIds = days.SelectMany(d => d.Items).Select(i => i.PlaceId).Distinct().ToList();
        var approved = await db.Places.Where(p => placeIds.Contains(p.Id) && p.Status == PlaceStatus.Approved).Select(p => p.Id).ToListAsync(ct);

        var it = new Itinerary
        {
            Title = title.Trim(), StartDate = startDate, OwnerId = groupId is null ? userId : null, GroupId = groupId,
            CreatedById = userId, Source = source, IsPublic = isPublic,
        };
        for (var i = 0; i < days.Count; i++)
        {
            var day = new ItineraryDay { ItineraryId = it.Id, DayNumber = i + 1, Note = Clean(days[i].Note) };
            var order = 0;
            foreach (var item in days[i].Items.Where(x => approved.Contains(x.PlaceId)).Take(ItineraryItem.MaxPerDay))
                day.Items.Add(new ItineraryItem
                {
                    DayId = day.Id, PlaceId = item.PlaceId, Order = order++, PlannedTime = item.PlannedTime,
                    StayMinutes = item.StayMinutes ?? RouteOptimizer.DefaultStayMinutes, Note = Clean(item.Note),
                });
            it.Days.Add(day);
        }
        db.Itineraries.Add(it);
        await db.SaveChangesAsync(ct);

        if (groupId is { } groupIdValue)
        {
            var actor = await db.Users.Where(u => u.Id == userId).Select(u => u.FullName).FirstAsync(ct);
            var members = await db.TripGroupMembers.Where(m => m.GroupId == groupIdValue && m.UserId != userId).Select(m => m.UserId).ToListAsync(ct);
            foreach (var m in members)
                await notifications.NotifyAsync(new NotifyCommand(m, NotificationType.GroupItinerary,
                    Messages.NotifyGroupItinerary(actor, it.Title), userId, TargetId: it.Id), ct);
        }
        return await GetAsync(userId, it.Id, ct);
    }

    public async Task<ItineraryDto> CopyAsync(Guid userId, Guid id, CopyItineraryRequest request, CancellationToken ct)
    {
        var source = await GetAsync(userId, id, ct); // public, mine, or of my group
        var days = source.Days.Select(d => new NewDayItems(
            d.Items.Select(i => new AddItemRequest(i.Place.Id, i.PlannedTime, i.StayMinutes, i.Note)).ToList(), d.Note)).ToList();
        if (days.Count == 0) days.Add(new NewDayItems([], null));
        var title = string.IsNullOrWhiteSpace(request.Title) ? Messages.ItineraryCopyTitle(source.Title) : request.Title.Trim();
        if (title.Length > Itinerary.TitleMaxLength) title = title[..Itinerary.TitleMaxLength];
        return await CreateWithDaysAsync(userId, title, request.StartDate ?? source.StartDate, null, ItinerarySource.Manual, days, ct, false);
    }

    public async Task<IReadOnlyList<ItinerarySummaryDto>> OfUserAsync(Guid ownerId, Guid? viewer, CancellationToken ct)
    {
        // XH09: none for users who blocked the owner or were blocked by them.
        if (viewer is { } me && me != ownerId && await TourV.Application.Social.PostQueries.BlockedWith(db, me).ContainsAsync(ownerId, ct)) return [];
        return await db.Itineraries.AsNoTracking()
            .Where(i => i.OwnerId == ownerId && (i.IsPublic || viewer == ownerId))
            .OrderByDescending(i => i.UpdatedAt)
            .Select(i => new ItinerarySummaryDto(i.Id, i.Title, i.StartDate, i.Days.Count, i.Days.SelectMany(d => d.Items).Count(),
                null, null, i.Source, i.IsPublic, i.UpdatedAt))
            .Take(50)
            .ToListAsync(ct);
    }

    public async Task<ItineraryDto> UpdateAsync(Guid userId, Guid id, UpdateItineraryRequest request, CancellationToken ct)
    {
        var it = await EditableAsync(userId, id, ct);
        it.Title = request.Title.Trim();
        it.StartDate = request.StartDate;
        it.IsPublic = request.IsPublic;
        await db.SaveChangesAsync(ct);
        return await GetAsync(userId, id, ct);
    }

    public async Task DeleteAsync(Guid userId, Guid id, CancellationToken ct)
    {
        var it = await EditableAsync(userId, id, ct);
        db.Itineraries.Remove(it);
        await db.SaveChangesAsync(ct);
    }

    public async Task<ItineraryDto> AddDayAsync(Guid userId, Guid id, CancellationToken ct)
    {
        var it = await EditableAsync(userId, id, ct, includeDays: true);
        if (it.Days.Count >= Itinerary.MaxDays)
            throw AppException.Validation(new Dictionary<string, string[]> { ["days"] = [Messages.ItineraryDays(Itinerary.MaxDays)] });
        db.ItineraryDays.Add(new ItineraryDay { ItineraryId = it.Id, DayNumber = it.Days.Count + 1 });
        Touch(it);
        await db.SaveChangesAsync(ct);
        return await GetAsync(userId, id, ct);
    }

    public async Task<ItineraryDto> DeleteDayAsync(Guid userId, Guid id, Guid dayId, CancellationToken ct)
    {
        var it = await EditableAsync(userId, id, ct, includeDays: true);
        var day = it.Days.FirstOrDefault(d => d.Id == dayId) ?? throw AppException.NotFound(Messages.ItineraryDayNotFound);
        if (it.Days.Count == 1)
            throw AppException.Validation(new Dictionary<string, string[]> { ["days"] = [Messages.ItineraryDays(Itinerary.MaxDays)] });
        db.ItineraryDays.Remove(day);
        await db.SaveChangesAsync(ct);
        // Renumber the following days (two steps to respect the unique index).
        var later = it.Days.Where(d => d.DayNumber > day.DayNumber).OrderBy(d => d.DayNumber).ToList();
        foreach (var d in later) d.DayNumber += 1000;
        await db.SaveChangesAsync(ct);
        foreach (var d in later) d.DayNumber -= 1001;
        Touch(it);
        await db.SaveChangesAsync(ct);
        return await GetAsync(userId, id, ct);
    }

    public async Task<ItineraryDto> AddItemAsync(Guid userId, Guid id, Guid dayId, AddItemRequest request, CancellationToken ct)
    {
        var it = await EditableAsync(userId, id, ct, includeDays: true);
        var day = it.Days.FirstOrDefault(d => d.Id == dayId) ?? throw AppException.NotFound(Messages.ItineraryDayNotFound);
        if (!await db.Places.AnyAsync(p => p.Id == request.PlaceId && p.Status == PlaceStatus.Approved, ct))
            throw AppException.NotFound(Messages.PlaceNotFound);
        var count = await db.ItineraryItems.CountAsync(x => x.DayId == dayId, ct);
        if (count >= ItineraryItem.MaxPerDay)
            throw AppException.Validation(new Dictionary<string, string[]> { ["placeId"] = [Messages.ItineraryDayFull(ItineraryItem.MaxPerDay)] });
        var max = await db.ItineraryItems.Where(x => x.DayId == dayId).Select(x => (int?)x.Order).MaxAsync(ct) ?? -1;
        db.ItineraryItems.Add(new ItineraryItem
        {
            DayId = day.Id, PlaceId = request.PlaceId, Order = max + 1, PlannedTime = request.PlannedTime,
            StayMinutes = request.StayMinutes ?? RouteOptimizer.DefaultStayMinutes, Note = Clean(request.Note),
        });
        Touch(it);
        await db.SaveChangesAsync(ct);
        return await GetAsync(userId, id, ct);
    }

    public async Task<ItineraryDto> UpdateItemAsync(Guid userId, Guid id, Guid itemId, UpdateItemRequest request, CancellationToken ct)
    {
        var it = await EditableAsync(userId, id, ct, includeDays: true);
        var item = await ItemAsync(it, itemId, ct);
        item.PlannedTime = request.PlannedTime;
        item.StayMinutes = request.StayMinutes;
        item.Note = Clean(request.Note);
        if (request.DayId is { } target && target != item.DayId)
        {
            if (it.Days.All(d => d.Id != target)) throw AppException.NotFound(Messages.ItineraryDayNotFound);
            // Moving into a full day breaks the same limit as adding to it.
            if (await db.ItineraryItems.CountAsync(x => x.DayId == target, ct) >= ItineraryItem.MaxPerDay)
                throw AppException.Validation(new Dictionary<string, string[]> { ["dayId"] = [Messages.ItineraryDayFull(ItineraryItem.MaxPerDay)] });
            item.DayId = target;
            item.Order = (await db.ItineraryItems.Where(x => x.DayId == target).Select(x => (int?)x.Order).MaxAsync(ct) ?? -1) + 1;
        }
        Touch(it);
        await db.SaveChangesAsync(ct);
        return await GetAsync(userId, id, ct);
    }

    public async Task<ItineraryDto> DeleteItemAsync(Guid userId, Guid id, Guid itemId, CancellationToken ct)
    {
        var it = await EditableAsync(userId, id, ct, includeDays: true);
        db.ItineraryItems.Remove(await ItemAsync(it, itemId, ct));
        Touch(it);
        await db.SaveChangesAsync(ct);
        return await GetAsync(userId, id, ct);
    }

    public async Task<ItineraryDto> ReorderAsync(Guid userId, Guid id, Guid dayId, ReorderRequest request, CancellationToken ct)
    {
        var it = await EditableAsync(userId, id, ct, includeDays: true);
        if (it.Days.All(d => d.Id != dayId)) throw AppException.NotFound(Messages.ItineraryDayNotFound);
        var items = await db.ItineraryItems.Where(x => x.DayId == dayId).ToListAsync(ct);
        if (items.Count != request.ItemIds.Count || items.Any(i => !request.ItemIds.Contains(i.Id)))
            throw AppException.BadRequest("reorder_mismatch", Messages.ItineraryReorderMismatch);
        for (var i = 0; i < request.ItemIds.Count; i++) items.First(x => x.Id == request.ItemIds[i]).Order = i;
        Touch(it);
        await db.SaveChangesAsync(ct);
        return await GetAsync(userId, id, ct);
    }

    /// <summary>ST05: optimises one day (and applies the order and planned times when asked).</summary>
    public async Task<OptimizeResultDto> OptimizeAsync(Guid userId, Guid id, OptimizeRequest request, CancellationToken ct)
    {
        var it = await EditableAsync(userId, id, ct, includeDays: true);
        var day = it.Days.FirstOrDefault(d => d.Id == request.DayId) ?? throw AppException.NotFound(Messages.ItineraryDayNotFound);
        var items = await db.ItineraryItems.Where(x => x.DayId == day.Id).OrderBy(x => x.Order).ToListAsync(ct);
        var placeIds = items.Select(i => i.PlaceId).ToList();
        var places = await db.Places.IgnoreQueryFilters().AsNoTracking().Where(p => placeIds.Contains(p.Id))
            .Select(p => new { p.Id, p.Name, Lat = p.Location.Y, Lng = p.Location.X, p.OpeningHours }).ToDictionaryAsync(p => p.Id, ct);

        var stops = items.Select(i => new RouteStop(i.Id, places[i.PlaceId].Name, places[i.PlaceId].Lat, places[i.PlaceId].Lng,
            i.StayMinutes, WeeklyOpeningHours.FromJson(places[i.PlaceId].OpeningHours))).ToList();
        var date = it.StartDate.AddDays(day.DayNumber - 1);
        var start = date.ToDateTime(request.StartTime ?? items.FirstOrDefault()?.PlannedTime ?? DefaultStart);

        var watch = Stopwatch.StartNew();
        var result = RouteOptimizer.Optimize(new RouteRequest(stops, start, request.StartLatitude, request.StartLongitude));
        watch.Stop();
        // Kept for the evaluation chapter (docs/metrics.md).
        logger.LogInformation("ST05 optimise: {Stops} stops, {Method}, {Before} km -> {After} km ({Saved}%), {Ms} ms, {Warnings} warnings",
            stops.Count, result.Method, result.KmBefore, result.KmAfter, result.SavedPercent, watch.ElapsedMilliseconds, result.Warnings.Count);

        if (request.Apply)
        {
            var byId = items.ToDictionary(i => i.Id);
            for (var i = 0; i < result.Order.Count; i++)
            {
                var item = byId[result.Order[i]];
                item.Order = i;
                item.PlannedTime = TimeOnly.FromDateTime(result.Schedule[i].Arrival);
            }
            Touch(it);
            await db.SaveChangesAsync(ct);
        }

        return new OptimizeResultDto(day.Id, result.Order,
            result.Schedule.Select(s => new OptimizedStopDto(s.Id, s.Name, TimeOnly.FromDateTime(s.Arrival), TimeOnly.FromDateTime(s.Departure),
                s.TravelKm, s.WaitMinutes, s.OpeningHoursOk)).ToList(),
            result.KmBefore, result.KmAfter, result.KmSaved, result.SavedPercent, result.Warnings, result.Method, request.Apply);
    }

    private async Task<bool> CanEditAsync(Itinerary it, Guid userId, CancellationToken ct) =>
        it.OwnerId == userId || (it.GroupId is { } g && await db.TripGroupMembers.AnyAsync(m => m.GroupId == g && m.UserId == userId, ct));

    private async Task<Itinerary> EditableAsync(Guid userId, Guid id, CancellationToken ct, bool includeDays = false)
    {
        var query = db.Itineraries.AsQueryable();
        if (includeDays) query = query.Include(i => i.Days);
        var it = await query.FirstOrDefaultAsync(i => i.Id == id, ct) ?? throw AppException.NotFound(Messages.ItineraryNotFound);
        if (!await CanEditAsync(it, userId, ct))
        {
            if (it.IsPublic) throw AppException.Forbidden("not_owner", Messages.NotYourContent);
            throw AppException.NotFound(Messages.ItineraryNotFound);
        }
        return it;
    }

    private async Task<ItineraryItem> ItemAsync(Itinerary it, Guid itemId, CancellationToken ct)
    {
        var dayIds = it.Days.Select(d => d.Id).ToList();
        return await db.ItineraryItems.FirstOrDefaultAsync(x => x.Id == itemId && dayIds.Contains(x.DayId), ct)
               ?? throw AppException.NotFound(Messages.ItineraryItemNotFound);
    }

    private static void Touch(Itinerary it) => it.UpdatedAt = DateTime.UtcNow;

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

internal sealed class CreateItineraryRequestValidator : AbstractValidator<CreateItineraryRequest>
{
    public CreateItineraryRequestValidator()
    {
        RuleFor(x => x.Title).NotEmpty().WithMessage(Messages.ItineraryTitleRequired).MaximumLength(Itinerary.TitleMaxLength);
        RuleFor(x => x.DayCount).InclusiveBetween(1, Itinerary.MaxDays).WithMessage(Messages.ItineraryDays(Itinerary.MaxDays));
    }
}

internal sealed class UpdateItineraryRequestValidator : AbstractValidator<UpdateItineraryRequest>
{
    public UpdateItineraryRequestValidator() =>
        RuleFor(x => x.Title).NotEmpty().WithMessage(Messages.ItineraryTitleRequired).MaximumLength(Itinerary.TitleMaxLength);
}

internal sealed class AddItemRequestValidator : AbstractValidator<AddItemRequest>
{
    public AddItemRequestValidator()
    {
        RuleFor(x => x.StayMinutes).InclusiveBetween(5, 720).When(x => x.StayMinutes.HasValue).WithMessage(Messages.StayMinutesRange);
        RuleFor(x => x.Note).MaximumLength(ItineraryItem.NoteMaxLength);
    }
}

internal sealed class UpdateItemRequestValidator : AbstractValidator<UpdateItemRequest>
{
    public UpdateItemRequestValidator()
    {
        RuleFor(x => x.StayMinutes).InclusiveBetween(5, 720).WithMessage(Messages.StayMinutesRange);
        RuleFor(x => x.Note).MaximumLength(ItineraryItem.NoteMaxLength);
    }
}

internal sealed class OptimizeRequestValidator : AbstractValidator<OptimizeRequest>
{
    public OptimizeRequestValidator() =>
        RuleFor(x => x).Must(x => x.StartLatitude.HasValue == x.StartLongitude.HasValue
                                  && (x.StartLatitude is null || TourV.Domain.Common.Geo.IsValidCoordinate(x.StartLatitude.Value, x.StartLongitude!.Value)))
            .WithName("startLatitude").WithMessage(Messages.CoordinatesInvalid);
}
