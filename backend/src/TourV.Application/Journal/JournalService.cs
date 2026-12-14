using FluentValidation;
using Microsoft.EntityFrameworkCore;
using TourV.Application.Abstractions;
using TourV.Application.Common;
using TourV.Application.Users;
using TourV.Domain.Common;
using TourV.Domain.Journal;
using TourV.Domain.Places;
using TourV.Domain.Users;

namespace TourV.Application.Journal;

public sealed record JournalPlaceDto(Guid Id, string Name, string CategoryName, string? ProvinceName, string? ThumbnailUrl, double Latitude, double Longitude);

public sealed record CollectionDto(Guid Id, string Name, string? Description, int PlaceCount, string? CoverUrl, DateTime UpdatedAt);
public sealed record CollectionItemDto(JournalPlaceDto Place, string? Note, DateTime AddedAt);
public sealed record CollectionDetailDto(Guid Id, string Name, string? Description, IReadOnlyList<CollectionItemDto> Items);
public sealed record SaveCollectionRequest(string Name, string? Description);
public sealed record CollectionNoteRequest(string? Note);
public sealed record SavedInDto(Guid CollectionId, string Name, bool Contains);

public sealed record CheckInRequest(Guid PlaceId, double Latitude, double Longitude, Visibility? Visibility, string? Note);
public sealed record CheckInDto(Guid Id, JournalPlaceDto Place, DateTime CheckedInAt, DateOnly LocalDate, Visibility Visibility, string? Note,
    double? DistanceMeters);

public sealed record FootprintPlaceDto(Guid PlaceId, string Name, double Latitude, double Longitude, string? ProvinceName, int Visits, DateTime LastVisitAt);
public sealed record FootprintProvinceDto(int Id, string Name, int Visits, int Places);
public sealed record FootprintDto(IReadOnlyList<FootprintPlaceDto> Places, IReadOnlyList<FootprintProvinceDto> Provinces, int TotalCheckIns, int TotalProvinces);

public sealed record CountDto(string Name, int Count);
/// <summary>ST04. Periods: Counts has 12 months (year view) or one entry per day of the month (month view).</summary>
public sealed record JourneyStatsDto(int Year, int? Month, int CheckIns, int Places, int Provinces, int NewPlaces,
    IReadOnlyList<int> Counts, IReadOnlyList<CountDto> ByCategory, IReadOnlyList<CountDto> TopProvinces,
    int AllTimePlaces, int AllTimeProvinces);

/// <summary>One check-in row used by the statistics (pure calculation, unit tested).</summary>
public sealed record CheckInRow(DateOnly LocalDate, Guid PlaceId, int? ProvinceId, string? ProvinceName, string CategoryName);

public static class JourneyStatsCalculator
{
    public const int MinYear = 2000;
    public const int MaxYear = 2100;

    public static JourneyStatsDto Compute(IReadOnlyCollection<CheckInRow> all, int year, int? month)
    {
        var inPeriod = all.Where(r => r.LocalDate.Year == year && (month is null || r.LocalDate.Month == month)).ToList();
        var periodStart = new DateOnly(year, month ?? 1, 1);
        var firstVisit = all.GroupBy(r => r.PlaceId).ToDictionary(g => g.Key, g => g.Min(r => r.LocalDate));
        var newPlaces = inPeriod.Select(r => r.PlaceId).Distinct().Count(p => firstVisit[p] >= periodStart);

        IReadOnlyList<int> counts = month is { } m
            ? Enumerable.Range(1, DateTime.DaysInMonth(year, m)).Select(d => inPeriod.Count(r => r.LocalDate.Day == d)).ToList()
            : Enumerable.Range(1, 12).Select(mm => inPeriod.Count(r => r.LocalDate.Month == mm)).ToList();

        return new JourneyStatsDto(
            year, month, inPeriod.Count,
            inPeriod.Select(r => r.PlaceId).Distinct().Count(),
            inPeriod.Where(r => r.ProvinceId != null).Select(r => r.ProvinceId).Distinct().Count(),
            newPlaces, counts,
            inPeriod.GroupBy(r => r.CategoryName).Select(g => new CountDto(g.Key, g.Count())).OrderByDescending(c => c.Count).ThenBy(c => c.Name).ToList(),
            inPeriod.Where(r => r.ProvinceName != null).GroupBy(r => r.ProvinceName!).Select(g => new CountDto(g.Key, g.Count()))
                .OrderByDescending(c => c.Count).ThenBy(c => c.Name).Take(5).ToList(),
            all.Select(r => r.PlaceId).Distinct().Count(),
            all.Where(r => r.ProvinceId != null).Select(r => r.ProvinceId).Distinct().Count());
    }
}

/// <summary>ST01 collections, ST02 check-ins, ST03 footprints and timeline, ST04 statistics.</summary>
public interface IJournalService
{
    Task<IReadOnlyList<CollectionDto>> CollectionsAsync(Guid userId, CancellationToken ct);
    Task<CollectionDto> CreateCollectionAsync(Guid userId, SaveCollectionRequest request, CancellationToken ct);
    Task<CollectionDto> UpdateCollectionAsync(Guid userId, Guid id, SaveCollectionRequest request, CancellationToken ct);
    Task DeleteCollectionAsync(Guid userId, Guid id, CancellationToken ct);
    Task<CollectionDetailDto> CollectionAsync(Guid userId, Guid id, CancellationToken ct);
    Task SavePlaceAsync(Guid userId, Guid collectionId, Guid placeId, CollectionNoteRequest request, CancellationToken ct);
    Task RemovePlaceAsync(Guid userId, Guid collectionId, Guid placeId, CancellationToken ct);
    Task<IReadOnlyList<SavedInDto>> SavedInAsync(Guid userId, Guid placeId, CancellationToken ct);

    Task<CheckInDto> CheckInAsync(Guid userId, CheckInRequest request, CancellationToken ct);
    Task DeleteCheckInAsync(Guid userId, Guid id, CancellationToken ct);
    Task<CursorPage<CheckInDto>> TimelineAsync(Guid userId, Guid? viewer, string? cursor, int limit, CancellationToken ct);
    Task<FootprintDto> FootprintsAsync(Guid userId, Guid? viewer, CancellationToken ct);
    Task<JourneyStatsDto> StatsAsync(Guid userId, Guid? viewer, int year, int? month, CancellationToken ct);
}

public sealed class JournalService(IAppDbContext db, TimeProvider clock) : IJournalService
{
    private IQueryable<JournalPlaceDto> PlaceDtos(IQueryable<Place> places) =>
        places.Select(p => new JournalPlaceDto(p.Id, p.Name, p.Category.Name, p.Province != null ? p.Province.Name : null,
            p.CoverImageUrl, p.Location.Y, p.Location.X));

    // ---------- ST01 collections
    public async Task<IReadOnlyList<CollectionDto>> CollectionsAsync(Guid userId, CancellationToken ct) =>
        await db.Collections.AsNoTracking().Where(c => c.OwnerId == userId).OrderByDescending(c => c.UpdatedAt)
            .Select(c => new CollectionDto(c.Id, c.Name, c.Description, c.Places.Count,
                (from cp in c.Places
                 join pi in db.PlaceImages on cp.PlaceId equals pi.PlaceId
                 orderby cp.CreatedAt descending, pi.DisplayOrder
                 select pi.Url).FirstOrDefault(),
                c.UpdatedAt))
            .ToListAsync(ct);

    public async Task<CollectionDto> CreateCollectionAsync(Guid userId, SaveCollectionRequest request, CancellationToken ct)
    {
        var c = new Collection { OwnerId = userId, Name = request.Name.Trim(), Description = Clean(request.Description) };
        db.Collections.Add(c);
        await db.SaveChangesAsync(ct);
        return new CollectionDto(c.Id, c.Name, c.Description, 0, null, c.UpdatedAt);
    }

    public async Task<CollectionDto> UpdateCollectionAsync(Guid userId, Guid id, SaveCollectionRequest request, CancellationToken ct)
    {
        var c = await OwnAsync(userId, id, ct);
        c.Name = request.Name.Trim();
        c.Description = Clean(request.Description);
        await db.SaveChangesAsync(ct);
        return (await CollectionsAsync(userId, ct)).First(x => x.Id == id);
    }

    public async Task DeleteCollectionAsync(Guid userId, Guid id, CancellationToken ct)
    {
        db.Collections.Remove(await OwnAsync(userId, id, ct));
        await db.SaveChangesAsync(ct);
    }

    public async Task<CollectionDetailDto> CollectionAsync(Guid userId, Guid id, CancellationToken ct)
    {
        var c = await db.Collections.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.OwnerId == userId, ct)
                ?? throw AppException.NotFound(Messages.CollectionNotFound);
        var items = await db.CollectionPlaces.AsNoTracking().Where(cp => cp.CollectionId == id)
            .OrderByDescending(cp => cp.CreatedAt)
            .Select(cp => new { cp.PlaceId, cp.Note, cp.CreatedAt }).ToListAsync(ct);
        var ids = items.Select(i => i.PlaceId).ToList();
        var places = await PlaceDtos(db.Places.AsNoTracking().Where(p => ids.Contains(p.Id))).ToDictionaryAsync(p => p.Id, ct);
        return new CollectionDetailDto(c.Id, c.Name, c.Description,
            items.Where(i => places.ContainsKey(i.PlaceId)).Select(i => new CollectionItemDto(places[i.PlaceId], i.Note, i.CreatedAt)).ToList());
    }

    /// <summary>Adds the place to the collection, or updates its private note.</summary>
    public async Task SavePlaceAsync(Guid userId, Guid collectionId, Guid placeId, CollectionNoteRequest request, CancellationToken ct)
    {
        var c = await OwnAsync(userId, collectionId, ct);
        if (!await db.Places.AnyAsync(p => p.Id == placeId && p.Status == PlaceStatus.Approved, ct))
            throw AppException.NotFound(Messages.PlaceNotFound);
        var item = await db.CollectionPlaces.FirstOrDefaultAsync(x => x.CollectionId == collectionId && x.PlaceId == placeId, ct);
        if (item is null) db.CollectionPlaces.Add(item = new CollectionPlace { CollectionId = collectionId, PlaceId = placeId });
        item.Note = Clean(request.Note);
        c.UpdatedAt = clock.GetUtcNow().UtcDateTime; // move the collection to the top
        await db.SaveChangesAsync(ct);
    }

    public async Task RemovePlaceAsync(Guid userId, Guid collectionId, Guid placeId, CancellationToken ct)
    {
        await OwnAsync(userId, collectionId, ct);
        await db.CollectionPlaces.Where(x => x.CollectionId == collectionId && x.PlaceId == placeId).ExecuteDeleteAsync(ct);
    }

    public async Task<IReadOnlyList<SavedInDto>> SavedInAsync(Guid userId, Guid placeId, CancellationToken ct) =>
        await db.Collections.AsNoTracking().Where(c => c.OwnerId == userId).OrderByDescending(c => c.UpdatedAt)
            .Select(c => new SavedInDto(c.Id, c.Name, c.Places.Any(p => p.PlaceId == placeId))).ToListAsync(ct);

    private async Task<Collection> OwnAsync(Guid userId, Guid id, CancellationToken ct) =>
        await db.Collections.FirstOrDefaultAsync(c => c.Id == id && c.OwnerId == userId, ct)
        ?? throw AppException.NotFound(Messages.CollectionNotFound);

    // ---------- ST02 check-in
    public async Task<CheckInDto> CheckInAsync(Guid userId, CheckInRequest request, CancellationToken ct)
    {
        var place = await db.Places.AsNoTracking().Where(p => p.Id == request.PlaceId && p.Status == PlaceStatus.Approved)
            .Select(p => new { Lat = p.Location.Y, Lng = p.Location.X }).FirstOrDefaultAsync(ct)
            ?? throw AppException.NotFound(Messages.PlaceNotFound);

        var now = clock.GetUtcNow().UtcDateTime;
        var today = CheckInRules.LocalDate(now);
        var distance = CheckInRules.Distance(place.Lat, place.Lng, request.Latitude, request.Longitude);
        var already = await db.CheckIns.AnyAsync(c => c.UserId == userId && c.PlaceId == request.PlaceId && c.LocalDate == today, ct);
        switch (CheckInRules.Validate(distance, already))
        {
            case CheckInError.TooFar:
                throw AppException.BadRequest("checkin_too_far", Messages.CheckInTooFar(distance, CheckInRules.MaxDistanceMeters));
            case CheckInError.AlreadyToday:
                throw AppException.Conflict("checkin_already_today", Messages.CheckInAlreadyToday);
        }

        var visibility = request.Visibility ?? (await AccountService.GetPrivacyAsync(db, userId, ct)).DefaultCheckInVisibility;
        var checkIn = new CheckIn
        {
            UserId = userId, PlaceId = request.PlaceId, CheckedInAt = now, LocalDate = today,
            Location = Geo.Point(request.Latitude, request.Longitude), DistanceMeters = Math.Round(distance, 1),
            Visibility = visibility, Note = Clean(request.Note),
        };
        db.CheckIns.Add(checkIn);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Two taps at once: the unique index (UserId, PlaceId, LocalDate) keeps one.
            throw AppException.Conflict("checkin_already_today", Messages.CheckInAlreadyToday);
        }
        var placeDto = await PlaceDtos(db.Places.AsNoTracking().Where(p => p.Id == request.PlaceId)).FirstAsync(ct);
        return new CheckInDto(checkIn.Id, placeDto, checkIn.CheckedInAt, checkIn.LocalDate, checkIn.Visibility, checkIn.Note, checkIn.DistanceMeters);
    }

    public async Task DeleteCheckInAsync(Guid userId, Guid id, CancellationToken ct)
    {
        var removed = await db.CheckIns.Where(c => c.Id == id && c.UserId == userId).ExecuteDeleteAsync(ct);
        if (removed == 0) throw AppException.NotFound(Messages.CheckInNotFound);
    }

    /// <summary>Check-ins of a user the viewer may see (per check-in visibility).</summary>
    private IQueryable<CheckIn> VisibleCheckIns(Guid userId, Guid? viewer)
    {
        var query = db.CheckIns.AsNoTracking().Where(c => c.UserId == userId);
        if (viewer == userId) return query;
        var follows = viewer is { } v && db.Follows.Any(f => f.FollowerId == v && f.FolloweeId == userId);
        return query.Where(c => c.Visibility == Visibility.Public || (c.Visibility == Visibility.Followers && follows));
    }

    /// <summary>ST03/ST04 respect the footprint visibility of TK05.</summary>
    private async Task EnsureFootprintVisibleAsync(Guid userId, Guid? viewer, CancellationToken ct)
    {
        if (viewer == userId) return;
        if (!await db.Users.AnyAsync(u => u.Id == userId && !u.IsDeleted, ct)) throw AppException.NotFound(Messages.UserNotFound);
        // XH09: two users who blocked each other (either way) do not see each other's check-ins, footprints or statistics.
        if (viewer is { } me && await TourV.Application.Social.PostQueries.BlockedWith(db, me).ContainsAsync(userId, ct))
            throw AppException.NotFound(Messages.UserNotFound);
        var setting = await db.UserPrivacySettings.Where(p => p.UserId == userId).Select(p => (Visibility?)p.FootprintVisibility).FirstOrDefaultAsync(ct)
                      ?? new UserPrivacySettings().FootprintVisibility;
        var allowed = setting switch
        {
            Visibility.Public => true,
            Visibility.Followers => viewer is { } v && await db.Follows.AnyAsync(f => f.FollowerId == v && f.FolloweeId == userId, ct),
            _ => false,
        };
        if (!allowed) throw AppException.Forbidden("footprint_private", Messages.FootprintPrivate);
    }

    public async Task<CursorPage<CheckInDto>> TimelineAsync(Guid userId, Guid? viewer, string? cursor, int limit, CancellationToken ct)
    {
        await EnsureFootprintVisibleAsync(userId, viewer, ct);
        limit = Math.Clamp(limit, 1, 50);
        var query = VisibleCheckIns(userId, viewer);
        if (Cursor.Decode(cursor) is { } c)
            query = query.Where(x => x.CheckedInAt < c.CreatedAt || (x.CheckedInAt == c.CreatedAt && x.Id.CompareTo(c.Id) < 0));
        var rows = await query.OrderByDescending(x => x.CheckedInAt).ThenByDescending(x => x.Id).Take(limit + 1).ToListAsync(ct);
        var hasMore = rows.Count > limit;
        if (hasMore) rows.RemoveAt(limit);
        var ids = rows.Select(r => r.PlaceId).Distinct().ToList();
        var places = await PlaceDtos(db.Places.IgnoreQueryFilters().AsNoTracking().Where(p => ids.Contains(p.Id))).ToDictionaryAsync(p => p.Id, ct);
        var mine = viewer == userId;
        var items = rows.Where(r => places.ContainsKey(r.PlaceId)).Select(r => new CheckInDto(r.Id, places[r.PlaceId], r.CheckedInAt, r.LocalDate,
            r.Visibility, r.Note, mine ? r.DistanceMeters : null)).ToList();
        return new CursorPage<CheckInDto>(items, hasMore ? new Cursor(rows[^1].CheckedInAt, rows[^1].Id).Encode() : null);
    }

    public async Task<FootprintDto> FootprintsAsync(Guid userId, Guid? viewer, CancellationToken ct)
    {
        await EnsureFootprintVisibleAsync(userId, viewer, ct);
        var rows = await (from c in VisibleCheckIns(userId, viewer)
                          join p in db.Places.IgnoreQueryFilters() on c.PlaceId equals p.Id
                          group new { c, p } by new { p.Id, p.Name, Lat = p.Location.Y, Lng = p.Location.X, p.ProvinceId,
                              ProvinceName = p.Province != null ? p.Province.Name : null } into g
                          select new { g.Key.Id, g.Key.Name, g.Key.Lat, g.Key.Lng, g.Key.ProvinceId, g.Key.ProvinceName,
                              Visits = g.Count(), Last = g.Max(x => x.c.CheckedInAt) })
            .ToListAsync(ct);
        var places = rows.OrderByDescending(r => r.Last)
            .Select(r => new FootprintPlaceDto(r.Id, r.Name, r.Lat, r.Lng, r.ProvinceName, r.Visits, r.Last)).ToList();
        var provinces = rows.Where(r => r.ProvinceId != null).GroupBy(r => new { r.ProvinceId, r.ProvinceName })
            .Select(g => new FootprintProvinceDto(g.Key.ProvinceId!.Value, g.Key.ProvinceName!, g.Sum(x => x.Visits), g.Count()))
            .OrderByDescending(p => p.Visits).ToList();
        return new FootprintDto(places, provinces, rows.Sum(r => r.Visits), provinces.Count);
    }

    public async Task<JourneyStatsDto> StatsAsync(Guid userId, Guid? viewer, int year, int? month, CancellationToken ct)
    {
        // ST04: a bad year/month is the caller's mistake (400), not a server error.
        if (year is < JourneyStatsCalculator.MinYear or > JourneyStatsCalculator.MaxYear || month is < 1 or > 12)
            throw AppException.Validation(new Dictionary<string, string[]> { [month is < 1 or > 12 ? "month" : "year"] = [Messages.StatsPeriodInvalid] });
        await EnsureFootprintVisibleAsync(userId, viewer, ct);
        var rows = await (from c in VisibleCheckIns(userId, viewer)
                          join p in db.Places.IgnoreQueryFilters() on c.PlaceId equals p.Id
                          select new CheckInRow(c.LocalDate, p.Id, p.ProvinceId, p.Province != null ? p.Province.Name : null, p.Category.Name))
            .ToListAsync(ct);
        return JourneyStatsCalculator.Compute(rows, year, month);
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

/// <summary>TK06: check-ins (location data) and collections are personal data.</summary>
public sealed class JournalDataEraser(IAppDbContext db) : IAccountDataEraser
{
    public async Task EraseAsync(Guid userId, CancellationToken ct)
    {
        await db.CheckIns.Where(c => c.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Collections.Where(c => c.OwnerId == userId).ExecuteDeleteAsync(ct);
    }
}

internal sealed class SaveCollectionRequestValidator : AbstractValidator<SaveCollectionRequest>
{
    public SaveCollectionRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage(Messages.CollectionNameRequired).MaximumLength(Collection.NameMaxLength);
        RuleFor(x => x.Description).MaximumLength(Collection.DescriptionMaxLength);
    }
}

internal sealed class CollectionNoteRequestValidator : AbstractValidator<CollectionNoteRequest>
{
    public CollectionNoteRequestValidator() => RuleFor(x => x.Note).MaximumLength(CollectionPlace.NoteMaxLength);
}

internal sealed class CheckInRequestValidator : AbstractValidator<CheckInRequest>
{
    public CheckInRequestValidator()
    {
        RuleFor(x => x).Must(x => Geo.IsValidCoordinate(x.Latitude, x.Longitude)).WithName("latitude").WithMessage(Messages.CoordinatesInvalid);
        RuleFor(x => x.Visibility).IsInEnum().When(x => x.Visibility.HasValue);
        RuleFor(x => x.Note).MaximumLength(CheckIn.NoteMaxLength);
    }
}
