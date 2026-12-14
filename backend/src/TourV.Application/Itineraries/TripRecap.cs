using Microsoft.EntityFrameworkCore;
using TourV.Application.Abstractions;
using TourV.Application.Common;
using TourV.Domain.Common;

namespace TourV.Application.Itineraries;

public enum TripRecapStatus : byte { NotStarted = 0, InProgress = 1, Finished = 2 }

public sealed record RecapStopDto(Guid PlaceId, string Name, double Latitude, double Longitude, DateTime CheckedInAt, bool Planned);

public sealed record RecapPhotoDto(Guid PostId, string Url);

/// <summary>
/// DistanceKm: straight lines between consecutive check-ins × RoadFactor (the ST05 assumption, no routing API).
/// Provinces: names of the provinces with a check-in. Photos: first photo of the viewer's own posts written during the trip.
/// </summary>
public sealed record TripRecapDto(Guid ItineraryId, string Title, DateOnly StartDate, DateOnly EndDate, TripRecapStatus Status,
    int PlannedStops, int VisitedPlannedStops, int ExtraPlaces, double DistanceKm, double RoadFactor, int ActiveDays,
    IReadOnlyList<string> Provinces, IReadOnlyList<RecapStopDto> CheckIns, IReadOnlyList<RecapPhotoDto> Photos, int PostCount);

public sealed record RecapCheckIn(Guid PlaceId, double Lat, double Lng, int? ProvinceId, DateTime CheckedInAt, DateOnly LocalDate);

public sealed record TripRecapNumbers(int PlannedStops, int VisitedPlannedStops, int ExtraPlaces, double DistanceKm, int ActiveDays,
    IReadOnlyList<int> ProvinceIds);

/// <summary>Trip recap (decided 2026-12-06): pure numbers from the plan and the traveller's own check-ins during the trip.</summary>
public static class TripRecapCalculator
{
    public static TripRecapStatus Status(DateOnly start, DateOnly end, DateOnly today) =>
        today < start ? TripRecapStatus.NotStarted : today <= end ? TripRecapStatus.InProgress : TripRecapStatus.Finished;

    /// <summary>Last day of the trip: StartDate + number of days − 1 (the start day when the plan has no days).</summary>
    public static DateOnly EndDate(DateOnly start, int dayCount) => start.AddDays(Math.Max(1, dayCount) - 1);

    public static TripRecapNumbers Compute(IReadOnlyCollection<Guid> plannedPlaceIds, IReadOnlyCollection<RecapCheckIn> checkIns)
    {
        var planned = plannedPlaceIds.ToHashSet();
        var ordered = checkIns.OrderBy(c => c.CheckedInAt).ToList();
        var visited = ordered.Select(c => c.PlaceId).Distinct().ToList();
        double km = 0;
        for (var i = 1; i < ordered.Count; i++)
            km += RouteOptimizer.RoadKm(ordered[i - 1].Lat, ordered[i - 1].Lng, ordered[i].Lat, ordered[i].Lng);
        return new TripRecapNumbers(planned.Count, visited.Count(planned.Contains), visited.Count(p => !planned.Contains(p)), Math.Round(km, 1),
            ordered.Select(c => c.LocalDate).Distinct().Count(),
            ordered.Where(c => c.ProvinceId is not null).Select(c => c.ProvinceId!.Value).Distinct().ToList());
    }
}

public interface ITripRecapService
{
    Task<TripRecapDto> GetAsync(Guid userId, Guid itineraryId, CancellationToken ct);
}

/// <summary>Only the owner or the group members (who can edit the itinerary) see a recap, built from their own check-ins and posts.</summary>
public sealed class TripRecapService(IAppDbContext db, IItineraryService itineraries, TimeProvider clock) : ITripRecapService
{
    public const int MaxPhotos = 12;

    /// <summary>Midnight of a Vietnam date, in UTC.</summary>
    private static DateTime StartUtc(DateOnly day) =>
        DateTime.SpecifyKind(day.ToDateTime(TimeOnly.MinValue) - VietnamTime.Offset, DateTimeKind.Utc);

    public async Task<TripRecapDto> GetAsync(Guid userId, Guid itineraryId, CancellationToken ct)
    {
        var it = await itineraries.GetAsync(userId, itineraryId, ct);
        if (!it.CanEdit) throw AppException.NotFound(Messages.ItineraryNotFound);

        var start = it.StartDate;
        var end = TripRecapCalculator.EndDate(start, it.Days.Count);
        var status = TripRecapCalculator.Status(start, end, VietnamTime.Today(clock));
        var planned = it.Days.SelectMany(d => d.Items).Select(i => i.Place.Id).Distinct().ToList();

        var rows = await (from c in db.CheckIns.AsNoTracking()
                          join p in db.Places on c.PlaceId equals p.Id
                          where c.UserId == userId && c.LocalDate >= start && c.LocalDate <= end
                          orderby c.CheckedInAt
                          select new { c.PlaceId, p.Name, Lat = p.Location.Y, Lng = p.Location.X, p.ProvinceId, c.CheckedInAt, c.LocalDate })
            .ToListAsync(ct);
        var numbers = TripRecapCalculator.Compute(planned,
            rows.Select(r => new RecapCheckIn(r.PlaceId, r.Lat, r.Lng, r.ProvinceId, r.CheckedInAt, r.LocalDate)).ToList());
        var provinces = await db.Provinces.AsNoTracking().Where(p => numbers.ProvinceIds.Contains(p.Id)).OrderBy(p => p.Name)
            .Select(p => p.Name).ToListAsync(ct);

        // Own posts written during the trip (dates in Vietnam time: UTC+7).
        var fromUtc = StartUtc(start);
        var toUtc = StartUtc(end.AddDays(1));
        var posts = db.Posts.AsNoTracking().Where(p => p.AuthorId == userId && !p.IsDeleted && !p.IsHidden
                                                       && p.CreatedAt >= fromUtc && p.CreatedAt < toUtc);
        var postCount = await posts.CountAsync(ct);
        var photos = await (from p in posts
                            from img in db.PostImages.Where(i => i.PostId == p.Id).OrderBy(i => i.Order).Take(1)
                            orderby p.CreatedAt
                            select new RecapPhotoDto(p.Id, img.Url)).Take(MaxPhotos).ToListAsync(ct);

        var plannedSet = planned.ToHashSet();
        return new TripRecapDto(it.Id, it.Title, start, end, status, numbers.PlannedStops, numbers.VisitedPlannedStops, numbers.ExtraPlaces,
            numbers.DistanceKm, RouteOptimizer.RoadFactor, numbers.ActiveDays, provinces,
            rows.Select(r => new RecapStopDto(r.PlaceId, r.Name, r.Lat, r.Lng, r.CheckedInAt, plannedSet.Contains(r.PlaceId))).ToList(),
            photos, postCount);
    }
}
