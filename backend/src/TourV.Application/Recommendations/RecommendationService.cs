using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TourV.Application.Abstractions;
using TourV.Application.Common;
using TourV.Application.Places;
using TourV.Domain.Common;
using TourV.Domain.Places;
using TourV.Domain.Seasons;

namespace TourV.Application.Recommendations;

public sealed record RecommendationQuery
{
    public double? Lat { get; init; }
    public double? Lng { get; init; }
    /// <summary>Search radius around the position (default 20 km).</summary>
    public double? RadiusKm { get; init; }
    public int? ProvinceId { get; init; }
    /// <summary>Optional category code (app quick chips: sightseeing, food, cafe, nature, culture-history), applied to candidates before scoring.</summary>
    public string? CategoryCode { get; init; }
    public int Limit { get; init; } = 10;
}

public sealed record DemoSignals(bool Reviews, bool CheckIns, bool Saves, bool Posts);
public sealed record RecommendationDto(PlaceSummaryDto Place, double Score, ScoreComponents Components, IReadOnlyList<string> Reasons,
    ScoreComponents Contributions, DemoSignals DemoSignals);

/// <summary>AI01: place recommendations with the score components (to explain them and to measure Precision@K).</summary>
public interface IRecommendationService
{
    Task<IReadOnlyList<RecommendationDto>> RecommendAsync(Guid userId, RecommendationQuery query, CancellationToken ct);

    /// <summary>Raw ranking (used by the AI itinerary and the Precision@K evaluation).</summary>
    Task<IReadOnlyList<ScoredCandidate>> RankAsync(Guid userId, RecommendationQuery query, int top, CancellationToken ct,
        IReadOnlyCollection<Guid>? excludeOverride = null);
}

public sealed class RecommendationService(IAppDbContext db, IGlobalRatingProvider ratings, IOptions<RecommendationWeights> weights,
    TimeProvider clock)
    : IRecommendationService
{
    public const double DefaultRadiusKm = 20;
    /// <summary>Base candidate slices per signal before AI01 ranking; prevents popularity-only early cutoff in large provinces.</summary>
    public const int CandidatePool = 400;
    private const int QualitySlice = 200;
    private const int DistanceSlice = 150;
    private const int InterestSlice = 150;
    private const int SeasonSlice = 50;
    private const int SocialSlice = 50;

    private sealed record Row(Guid Id, int CategoryId, double Lat, double Lng, int RatingCount, double RatingAverage, List<int> Tags,
        int CheckIns, int Saves, int Posts, int Followees);

    public async Task<IReadOnlyList<ScoredCandidate>> RankAsync(Guid userId, RecommendationQuery q, int top, CancellationToken ct,
        IReadOnlyCollection<Guid>? excludeOverride = null)
    {
        var (taste, activeFollowees) = await TasteAsync(userId, ct);
        var activeSeasonIds = await ActiveSeasonIdsAsync(ct);
        var (rows, origin, _) = await CandidatesAsync(userId, q, taste, activeFollowees, activeSeasonIds, ct, excludeOverride);
        var c = await ratings.GetMeanAsync(ct);
        var seasons = await InSeasonAsync(rows.Select(r => r.Id), activeSeasonIds, ct);
        var features = rows.Select(r => new CandidateFeatures(r.Id, r.Tags, r.CategoryId,
                origin is null ? null : Geo.HaversineMeters(origin.Value.Lat, origin.Value.Lng, r.Lat, r.Lng) / 1000,
                BayesianRating.Score(r.RatingCount, r.RatingAverage, c), r.CheckIns, r.Saves, r.Posts, r.Followees, seasons.ContainsKey(r.Id)))
            .ToList();
        return PlaceRecommender.Rank(features, taste, weights.Value, top);
    }

    public async Task<IReadOnlyList<RecommendationDto>> RecommendAsync(Guid userId, RecommendationQuery q, CancellationToken ct)
    {
        var (taste, activeFollowees) = await TasteAsync(userId, ct);
        var activeSeasonIds = await ActiveSeasonIdsAsync(ct);
        var (rows, origin, _) = await CandidatesAsync(userId, q, taste, activeFollowees, activeSeasonIds, ct, null);
        var c = await ratings.GetMeanAsync(ct);
        var byId = rows.ToDictionary(r => r.Id);
        var seasons = await InSeasonAsync(rows.Select(r => r.Id), activeSeasonIds, ct);
        var features = rows.Select(r => new CandidateFeatures(r.Id, r.Tags, r.CategoryId,
                origin is null ? null : Geo.HaversineMeters(origin.Value.Lat, origin.Value.Lng, r.Lat, r.Lng) / 1000,
                BayesianRating.Score(r.RatingCount, r.RatingAverage, c), r.CheckIns, r.Saves, r.Posts, r.Followees, seasons.ContainsKey(r.Id)))
            .ToList();
        var ranked = PlaceRecommender.Rank(features, taste, weights.Value, Math.Clamp(q.Limit, 1, 50));

        var ids = ranked.Select(r => r.PlaceId).ToList();
        var demoUsers = db.Users.Where(u => u.Email != null && u.Email.EndsWith(CommunityPrices.DemoSuffix)).Select(u => u.Id);
        var places = await db.Places.AsNoTracking().Where(p => ids.Contains(p.Id))
            .Select(p => new
            {
                p.Id, p.Name, p.CategoryId, CategoryName = p.Category.Name, p.ProvinceId,
                ProvinceName = p.Province != null ? p.Province.Name : null, p.Address,
                Thumbnail = p.CoverImageUrl, p.CoverKind,
                Demo = new DemoSignals(
                    db.Reviews.Any(x => x.PlaceId == p.Id && demoUsers.Contains(x.UserId)),
                    db.CheckIns.Any(x => x.PlaceId == p.Id && x.Visibility != Visibility.Private && demoUsers.Contains(x.UserId)),
                    db.CollectionPlaces.Any(x => x.PlaceId == p.Id && db.Collections.Any(c => c.Id == x.CollectionId && demoUsers.Contains(c.OwnerId))),
                    db.PostPlaces.Any(x => x.PlaceId == p.Id && db.Posts.Any(post => post.Id == x.PostId &&
                        post.Visibility == Visibility.Public && !post.IsHidden && !post.IsDeleted && demoUsers.Contains(post.AuthorId)))),
            })
            .ToDictionaryAsync(p => p.Id, ct);
        var tagNames = await db.Tags.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Name, ct);
        var categoryNames = await db.Categories.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Name, ct);

        var result = new List<RecommendationDto>();
        foreach (var s in ranked)
        {
            var r = byId[s.PlaceId];
            var p = places[s.PlaceId];
            double? km = origin is null ? null : Math.Round(Geo.HaversineMeters(origin.Value.Lat, origin.Value.Lng, r.Lat, r.Lng) / 1000, 2);
            var bayes = PlaceMapping.Score(r.RatingCount, r.RatingAverage, c);
            var reasons = new List<string>();
            var matched = r.Tags.Where(taste.InterestTagIds.Contains).Select(t => tagNames.GetValueOrDefault(t)).OfType<string>().ToList();
            if (matched.Count > 0) reasons.Add(Messages.ReasonInterests(string.Join(", ", matched)));
            else if (taste.FavouriteCategoryIds.Contains(r.CategoryId)) reasons.Add(Messages.ReasonCategory(categoryNames[r.CategoryId]));
            if (km is { } d) reasons.Add(Messages.ReasonDistance(d));
            if (r.RatingCount > 0) reasons.Add(Messages.ReasonRating(bayes, r.RatingCount));
            if (r.Followees > 0) reasons.Add(Messages.ReasonSocial(r.Followees));
            if (r.CheckIns > 0) reasons.Add(Messages.ReasonPopular(r.CheckIns));
            if (seasons.TryGetValue(r.Id, out var seasonName)) reasons.Add(Messages.ReasonSeason(seasonName));

            result.Add(new RecommendationDto(
                new PlaceSummaryDto(p.Id, p.Name, p.CategoryId, p.CategoryName, p.ProvinceId, p.ProvinceName, p.Address, r.Lat, r.Lng,
                    bayes, r.RatingCount, p.Thumbnail, km, p.CoverKind),
                s.Score, s.Components, reasons, s.Contributions, p.Demo));
        }
        return result;
    }

    private async Task<List<Guid>> ActiveSeasonIdsAsync(CancellationToken ct)
    {
        var month = VietnamTime.Today(clock).Month;
        var all = await db.Seasons.AsNoTracking()
            .Where(s => s.IsActive && s.Kind != SeasonKind.Hazard)
            .Select(s => new { s.Id, s.StartMonth, s.EndMonth })
            .ToListAsync(ct);
        return all.Where(s => SeasonCalendar.Covers(s.StartMonth, s.EndMonth, month)).Select(s => s.Id).ToList();
    }

    /// <summary>S6: places of an active, non-hazard season covering this month (Vietnam time), with the season name.</summary>
    private async Task<Dictionary<Guid, string>> InSeasonAsync(IEnumerable<Guid> placeIds, IReadOnlyCollection<Guid> activeSeasonIds,
        CancellationToken ct)
    {
        var ids = placeIds.ToList();
        if (ids.Count == 0 || activeSeasonIds.Count == 0) return new Dictionary<Guid, string>();
        var rows = await (from sp in db.SeasonPlaces.AsNoTracking()
                          join s in db.Seasons.AsNoTracking() on sp.SeasonId equals s.Id
                          where ids.Contains(sp.PlaceId) && activeSeasonIds.Contains(sp.SeasonId)
                          select new { sp.PlaceId, s.Name }).ToListAsync(ct);
        return rows.GroupBy(r => r.PlaceId).ToDictionary(g => g.Key, g => g.First().Name);
    }

    /// <summary>
    /// Step 1 of AI01: approved tourist places in the radius/province, excluding places the user already checked in at.
    /// Uses a multi-signal candidate union (quality, proximity, interests, season, social) so dense provinces do not
    /// discard nearby or relevant low-review places before PlaceRecommender.Rank runs.
    /// </summary>
    private async Task<(List<Row> Rows, (double Lat, double Lng)? Origin, int Total)> CandidatesAsync(
        Guid userId, RecommendationQuery q, UserTaste taste, List<Guid> activeFollowees, List<Guid> activeSeasonIds,
        CancellationToken ct, IReadOnlyCollection<Guid>? excludeOverride)
    {
        if (q.Lat is null && q.ProvinceId is null) throw AppException.BadRequest("recommend_need_area", Messages.RecommendNeedArea);

        var query = db.Places.AsNoTracking().Where(p => p.Status == PlaceStatus.Approved && !p.IsDeleted && !p.Category.IsEmergency);
        if (excludeOverride is not null)
            query = query.Where(p => !excludeOverride.Contains(p.Id));
        else
            query = query.Where(p => !db.CheckIns.Any(c => c.UserId == userId && c.PlaceId == p.Id));

        (double Lat, double Lng)? origin = null;
        NetTopologySuite.Geometries.Point? point = null;
        if (q.Lat is { } lat && q.Lng is { } lng)
        {
            origin = (lat, lng);
            point = Geo.Point(lat, lng);
            var radius = (q.RadiusKm ?? DefaultRadiusKm) * 1000;
            query = query.Where(p => p.Location.IsWithinDistance(point, radius));
        }
        if (q.ProvinceId is { } provinceId) query = query.Where(p => p.ProvinceId == provinceId);
        if (!string.IsNullOrWhiteSpace(q.CategoryCode))
        {
            var categoryCode = q.CategoryCode.Trim();
            query = query.Where(p => p.Category.Code == categoryCode);
        }

        var candidateIds = await query
            .OrderByDescending(p => p.RatingCount * p.RatingAverage + p.Images.Count())
            .Take(QualitySlice)
            .Select(p => p.Id)
            .ToListAsync(ct);

        // Only gather extra signal slices when the area actually has more places than the base slice.
        if (candidateIds.Count >= QualitySlice)
        {
            var idSet = candidateIds.ToHashSet();
            if (point is not null)
            {
                var nearest = await query
                    .OrderBy(p => p.Location.Distance(point))
                    .Take(DistanceSlice)
                    .Select(p => p.Id)
                    .ToListAsync(ct);
                idSet.UnionWith(nearest);
            }
            if (taste.InterestTagIds.Count > 0 || taste.FavouriteCategoryIds.Count > 0)
            {
                var interestTags = taste.InterestTagIds;
                var favCats = taste.FavouriteCategoryIds;
                var interestQuery = query.Where(p => favCats.Contains(p.CategoryId) || p.Tags.Any(t => interestTags.Contains(t.TagId)));
                var ordered = point is not null
                    ? interestQuery.OrderBy(p => p.Location.Distance(point))
                    : interestQuery.OrderByDescending(p => p.RatingCount * p.RatingAverage + p.Images.Count());
                idSet.UnionWith(await ordered.Take(InterestSlice).Select(p => p.Id).ToListAsync(ct));
            }
            if (activeSeasonIds.Count > 0)
            {
                var seasonal = await query
                    .Where(p => db.SeasonPlaces.Any(sp => sp.PlaceId == p.Id && activeSeasonIds.Contains(sp.SeasonId)))
                    .OrderByDescending(p => p.RatingCount * p.RatingAverage + p.Images.Count())
                    .Take(SeasonSlice)
                    .Select(p => p.Id)
                    .ToListAsync(ct);
                idSet.UnionWith(seasonal);
            }
            if (activeFollowees.Count > 0)
            {
                var social = await query
                    .Where(p => db.Follows.Any(f => f.FollowerId == userId && activeFollowees.Contains(f.FolloweeId) &&
                        (db.CheckIns.Any(c => c.UserId == f.FolloweeId && c.PlaceId == p.Id && c.Visibility != Visibility.Private)
                         || db.Reviews.Any(r => r.UserId == f.FolloweeId && r.PlaceId == p.Id && r.Rating >= 4))))
                    .Take(SocialSlice)
                    .Select(p => p.Id)
                    .ToListAsync(ct);
                idSet.UnionWith(social);
            }
            candidateIds = idSet.ToList();
        }

        if (candidateIds.Count == 0) return ([], origin, 0);

        var rows = await query
            .Where(p => candidateIds.Contains(p.Id))
            .Select(p => new Row(p.Id, p.CategoryId, p.Location.Y, p.Location.X, p.RatingCount, p.RatingAverage,
                p.Tags.Select(t => t.TagId).ToList(),
                // S4 popularity counts only non-private check-ins and public, visible, non-deleted posts.
                db.CheckIns.Count(c => c.PlaceId == p.Id && c.Visibility != Visibility.Private),
                db.CollectionPlaces.Count(c => c.PlaceId == p.Id),
                db.PostPlaces.Count(x => x.PlaceId == p.Id && db.Posts.Any(post =>
                    post.Id == x.PostId && post.Visibility == Visibility.Public && !post.IsHidden && !post.IsDeleted)),
                // S5 social never exposes Private check-ins and excludes blocked or soft-deleted followees.
                db.Follows.Count(f => f.FollowerId == userId && activeFollowees.Contains(f.FolloweeId) &&
                    (db.CheckIns.Any(c => c.UserId == f.FolloweeId && c.PlaceId == p.Id && c.Visibility != Visibility.Private)
                     || db.Reviews.Any(r => r.UserId == f.FolloweeId && r.PlaceId == p.Id && r.Rating >= 4)))))
            .ToListAsync(ct);
        return (rows, origin, rows.Count);
    }

    /// <summary>S1 user side: interests (TK04) + categories the user often checks in at or saves; active non-blocked followees for S5.</summary>
    private async Task<(UserTaste Taste, List<Guid> ActiveFollowees)> TasteAsync(Guid userId, CancellationToken ct)
    {
        var interests = await db.UserInterests.Where(i => i.UserId == userId).Select(i => i.TagId).ToListAsync(ct);
        var checkInCategories = await (from c in db.CheckIns
                                       join p in db.Places on c.PlaceId equals p.Id
                                       where c.UserId == userId
                                       select p.CategoryId).ToListAsync(ct);
        var savedCategories = await (from cp in db.CollectionPlaces
                                     join col in db.Collections on cp.CollectionId equals col.Id
                                     join p in db.Places on cp.PlaceId equals p.Id
                                     where col.OwnerId == userId
                                     select p.CategoryId).ToListAsync(ct);
        var blocked = await db.UserBlocks.AsNoTracking()
            .Where(b => b.BlockerId == userId || b.BlockedId == userId)
            .Select(b => b.BlockerId == userId ? b.BlockedId : b.BlockerId)
            .ToListAsync(ct);
        var activeFollowees = await (from f in db.Follows.AsNoTracking()
                                     join u in db.Users.AsNoTracking() on f.FolloweeId equals u.Id
                                     where f.FollowerId == userId && !u.IsDeleted && !blocked.Contains(f.FolloweeId)
                                     select f.FolloweeId).ToListAsync(ct);
        return (new UserTaste(interests, PlaceRecommender.FavouriteCategories(checkInCategories.Concat(savedCategories)), activeFollowees.Count),
            activeFollowees);
    }
}

internal sealed class RecommendationQueryValidator : AbstractValidator<RecommendationQuery>
{
    public RecommendationQueryValidator()
    {
        RuleFor(x => x).Must(x => x.Lat.HasValue == x.Lng.HasValue).WithName("lat").WithMessage(Messages.CoordinatesPair);
        RuleFor(x => x).Must(x => x.Lat is null || Geo.IsValidCoordinate(x.Lat.Value, x.Lng ?? 0)).WithName("lat").WithMessage(Messages.CoordinatesInvalid);
        RuleFor(x => x.RadiusKm).InclusiveBetween(PlaceLimits.MinRadiusKm, PlaceLimits.MaxRadiusKm).When(x => x.RadiusKm.HasValue)
            .WithMessage(Messages.RadiusRange(PlaceLimits.MinRadiusKm, PlaceLimits.MaxRadiusKm));
        RuleFor(x => x.Limit).InclusiveBetween(1, 50);
        RuleFor(x => x.CategoryCode).MaximumLength(50);
    }
}
