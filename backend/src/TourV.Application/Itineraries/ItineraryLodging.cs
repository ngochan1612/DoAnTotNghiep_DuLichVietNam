using Microsoft.EntityFrameworkCore;
using TourV.Application.Abstractions;
using TourV.Application.Ai;
using TourV.Application.Common;
using TourV.Application.Places;
using TourV.Domain.Common;
using TourV.Domain.Places;
using TourV.Domain.Prices;

namespace TourV.Application.Itineraries;

/// <summary>
/// One place to stay. Rating: displayed (Bayes) score, null without reviews. RoomPrice: community median of approved
/// "Phòng" reports of the last 6 months (null with fewer than 5). PostCount: public posts tagged with the place.
/// RoomPriceEstimate (decided 2026-12-06): when RoomPrice is null, the median room price of places to stay within 2 km
/// (Nearby) or in the province (Province); always shown as an estimate and never used by the price limit.
/// DefaultRoomPriceMin/Max (chốt 09/12/2026): when there is neither, the default range per night from
/// data/seed/default-reference-prices.json, shown as "Giá tham khảo" with its source; never used by the price limit.
/// </summary>
public sealed record LodgingSuggestionDto(Guid PlaceId, string Name, string? Address, string? ThumbnailUrl, double DistanceKm,
    double? Rating, int RatingCount, long? RoomPrice, int PostCount, PlaceCoverKind ThumbnailKind, long? RoomPriceEstimate = null,
    PriceEstimateScope? RoomPriceEstimateScope = null, long? DefaultRoomPriceMin = null, long? DefaultRoomPriceMax = null,
    string? DefaultPriceSource = null, string? DefaultPriceSourceUrl = null);

/// <summary>HasStops: false when the day has no stops yet (no centre, so no suggestions).</summary>
public sealed record DayLodgingDto(int DayNumber, DateOnly Date, bool HasStops, IReadOnlyList<LodgingSuggestionDto> Places);

public sealed record ItineraryLodgingDto(long? MaxPrice, IReadOnlyList<DayLodgingDto> Days);

public sealed record LodgingCandidate(Guid PlaceId, double DistanceKm, double BayesRating, long? RoomPrice);

/// <summary>
/// LT01 (decided 2026-12-04): places to stay near the stops of a day, ranked only from community data, no AI.
/// Score = 0.6 · Bayes rating / 5 + 0.4 · 1 / (1 + d_km / 3), d = distance to the centre of the day's stops.
/// A price limit removes places whose community room price is above it; places without enough price reports stay
/// (the app shows "chưa đủ báo giá"), as in the AI itinerary budget.
/// </summary>
public static class LodgingRanker
{
    public const double QualityWeight = 0.6;
    public const double DistanceWeight = 0.4;
    /// <summary>At this distance the distance part is worth half.</summary>
    public const double DistanceHalfKm = 3;
    public const double SearchRadiusKm = 10;
    public const int PerDay = 5;

    public static double Score(double bayesRating, double distanceKm) =>
        QualityWeight * Math.Clamp(bayesRating / 5, 0, 1) + DistanceWeight / (1 + Math.Max(0, distanceKm) / DistanceHalfKm);

    public static bool WithinBudget(long? roomPrice, long? maxPrice) => maxPrice is null || roomPrice is null || roomPrice <= maxPrice;

    public static IReadOnlyList<LodgingCandidate> Rank(IEnumerable<LodgingCandidate> candidates, long? maxPrice, int top = PerDay) =>
        candidates.Where(c => WithinBudget(c.RoomPrice, maxPrice))
            .OrderByDescending(c => Score(c.BayesRating, c.DistanceKm)).ThenBy(c => c.DistanceKm).ThenBy(c => c.PlaceId)
            .Take(top).ToList();

    /// <summary>Centre of the stops of one day (mean of the coordinates: the stops are close together). Null without stops.</summary>
    public static (double Lat, double Lng)? Centre(IReadOnlyCollection<(double Lat, double Lng)> stops) =>
        stops.Count == 0 ? null : (stops.Average(s => s.Lat), stops.Average(s => s.Lng));
}

public interface IItineraryLodgingService
{
    Task<ItineraryLodgingDto> GetAsync(Guid userId, Guid itineraryId, long? maxPrice, CancellationToken ct);
}

public sealed class ItineraryLodgingService(IAppDbContext db, IItineraryService itineraries, IGlobalRatingProvider ratings, TimeProvider clock,
    IDefaultPriceTable defaults) : IItineraryLodgingService
{
    public const string LodgingCategory = "lodging";

    /// <summary>Nearest places to stay read per day before ranking (keeps the query fast in dense cities).</summary>
    public const int NearestPerDay = 100;

    public async Task<ItineraryLodgingDto> GetAsync(Guid userId, Guid itineraryId, long? maxPrice, CancellationToken ct)
    {
        if (maxPrice is < 0 or > PriceRules.MaxPrice)
            throw AppException.Validation(new Dictionary<string, string[]> { ["maxPrice"] = [Messages.LodgingMaxPriceInvalid] });

        var it = await itineraries.GetAsync(userId, itineraryId, ct); // same visibility rules as the itinerary itself
        var inItinerary = it.Days.SelectMany(d => d.Items).Select(i => i.Place.Id).ToHashSet();
        var mean = await ratings.GetMeanAsync(ct);
        var today = VietnamTime.Today(clock);
        var defaultRoom = DefaultPriceRules.Find(defaults.Items, DefaultPriceGroup.LodgingNight);

        var days = new List<DayLodgingDto>();
        foreach (var day in it.Days.OrderBy(d => d.DayNumber))
        {
            if (LodgingRanker.Centre(day.Items.Select(i => (i.Place.Latitude, i.Place.Longitude)).ToList()) is not { } centre)
            {
                days.Add(new DayLodgingDto(day.DayNumber, day.Date, false, []));
                continue;
            }

            var point = Geo.Point(centre.Lat, centre.Lng);
            var rows = await db.Places.AsNoTracking()
                .Where(p => p.Status == PlaceStatus.Approved && !p.IsDeleted && p.Category.Code == LodgingCategory
                            && p.Location.IsWithinDistance(point, LodgingRanker.SearchRadiusKm * 1000))
                .OrderBy(p => p.Location.Distance(point))
                .Take(NearestPerDay)
                .Select(p => new
                {
                    p.Id, p.Name, p.Address, Lat = p.Location.Y, Lng = p.Location.X, p.RatingCount, p.RatingAverage, p.CategoryId, p.ProvinceId,
                    Thumb = p.CoverImageUrl, p.CoverKind,
                })
                .ToListAsync(ct);
            rows = rows.Where(r => !inItinerary.Contains(r.Id)).ToList();

            var prices = await ReferencePrices.ForPlacesAsync(db, rows.ToDictionary(r => r.Id, _ => LodgingCategory), today, ct);
            var ranked = LodgingRanker.Rank(rows.Select(r => new LodgingCandidate(r.Id,
                Geo.HaversineMeters(centre.Lat, centre.Lng, r.Lat, r.Lng) / 1000,
                BayesianRating.Score(r.RatingCount, r.RatingAverage, mean),
                prices.TryGetValue(r.Id, out var price) ? price : null)), maxPrice);

            var ids = ranked.Select(x => x.PlaceId).ToList();
            var posts = await (from pp in db.PostPlaces.AsNoTracking()
                               join post in db.Posts on pp.PostId equals post.Id
                               where ids.Contains(pp.PlaceId) && post.Visibility == Visibility.Public && !post.IsHidden
                               group pp by pp.PlaceId into g
                               select new { PlaceId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.PlaceId, x => x.Count, ct);

            var byId = rows.ToDictionary(r => r.Id);
            var estimates = await AreaPrices.EstimateAsync(db, ranked.Where(x => x.RoomPrice is null).Select(x => byId[x.PlaceId])
                .Select(r => new AreaPriceTarget(r.Id, r.CategoryId, r.ProvinceId, r.Lat, r.Lng)).ToList(), PriceItemType.Room, today, ct);
            days.Add(new DayLodgingDto(day.DayNumber, day.Date, true, ranked.Select(x =>
            {
                var r = byId[x.PlaceId];
                var estimate = x.RoomPrice is null ? estimates.GetValueOrDefault((r.Id, PriceItemType.Room)) : null;
                var fallback = x.RoomPrice is null && estimate is null ? defaultRoom : null;
                return new LodgingSuggestionDto(r.Id, r.Name, r.Address, r.Thumb, Math.Round(x.DistanceKm, 1),
                    r.RatingCount > 0 ? PlaceMapping.Score(r.RatingCount, r.RatingAverage, mean) : null, r.RatingCount, x.RoomPrice,
                    posts.GetValueOrDefault(r.Id), r.CoverKind, estimate is null ? null : (long)Math.Round(estimate.Summary.Median),
                    estimate?.Scope, fallback?.Min, fallback?.Max, fallback?.Source, fallback?.SourceUrl);
            }).ToList()));
        }
        return new ItineraryLodgingDto(maxPrice, days);
    }
}
