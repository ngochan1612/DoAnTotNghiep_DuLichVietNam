using Microsoft.EntityFrameworkCore;
using TourV.Application.Abstractions;
using TourV.Application.Common;
using TourV.Domain.Common;
using TourV.Domain.Places;

namespace TourV.Application.Places;

/// <summary>DD01 search, DD02 map, DD03 detail. Only approved, not deleted places are visible.</summary>
public interface IPlaceService
{
    Task<PagedResult<PlaceSummaryDto>> SearchAsync(PlaceSearchQuery query, CancellationToken ct);
    Task<IReadOnlyList<PlaceMarkerDto>> MapAsync(PlaceMapQuery query, CancellationToken ct);
    Task<PlaceDetailDto> GetAsync(Guid id, Guid? currentUserId, CancellationToken ct);
    Task<IReadOnlyList<TagDto>> GetTagsAsync(CancellationToken ct);
}

public sealed class PlaceService(IAppDbContext db, IGlobalRatingProvider ratings, TimeProvider clock) : IPlaceService
{
    private const int LatestReviewCount = 5;

    /// <summary>Approved tourist places. Emergency facilities (AT03) are listed by the emergency directory only.</summary>
    private IQueryable<Place> Visible => db.Places.AsNoTracking()
        .Where(p => p.Status == PlaceStatus.Approved && !p.IsDeleted && !p.Category.IsEmergency);

    /// <summary>Result of the keyword search: the filtered places, and whether the keyword named an area (ranking ignores the name prefix then).</summary>
    private sealed record KeywordMatch(IQueryable<Place> Query, bool IsArea);

    /// <summary>
    /// DD01 keyword (in search form, "đ" -> "d"): the official name, another name or the address contains it; or it names an
    /// area: a current province (all its places, also with "TP."/"Tỉnh" or another spelling such as "Sài Gòn"), one merged in
    /// 2025 ("Hà Giang": places of the current province within <see cref="FormerProvinces.RadiusKm"/> km of its former
    /// capital) or a well-known destination ("Phú Quốc", "Đà Lạt": places around it). When the whole phrase matches nothing,
    /// "kind + area" queries ("cà phê Đà Lạt", "phở Hà Nội") search the kind (category, or the remaining words) in the area.
    /// </summary>
    private async Task<KeywordMatch> MatchKeywordAsync(IQueryable<Place> query, string raw, string keyword, CancellationToken ct)
    {
        IQueryable<Place> Text(IQueryable<Place> q, string k) => q.Where(p => p.SearchName.Contains(k)
                                                                               || (p.SearchAliases != null && p.SearchAliases.Contains(k))
                                                                               || (p.SearchAddress != null && p.SearchAddress.Contains(k)));
        IQueryable<Place> InArea(IQueryable<Place> q, int provinceId, double? lat, double? lng, double radiusKm)
        {
            if (lat is not { } y || lng is not { } x || radiusKm <= 0) return q.Where(p => p.ProvinceId == provinceId);
            var (centre, metres) = (Geo.Point(y, x), radiusKm * 1000);
            return q.Where(p => p.ProvinceId == provinceId && p.Location.IsWithinDistance(centre, metres));
        }

        // "TP. Hồ Chí Minh", "Tỉnh Hà Giang": the prefix is dropped on both sides before comparing with province names.
        var provinceKey = PlaceKeyword.ProvinceKey(keyword);
        var provinces = await db.Provinces.AsNoTracking().Select(p => new { p.Id, p.Name }).ToListAsync(ct);
        if (provinces.FirstOrDefault(p => PlaceKeyword.ProvinceKey(p.Name) == provinceKey) is { } province)
        {
            var id = province.Id;
            return new(query.Where(p => p.ProvinceId == id || p.SearchName.Contains(keyword)
                                        || (p.SearchAliases != null && p.SearchAliases.Contains(keyword))
                                        || (p.SearchAddress != null && p.SearchAddress.Contains(keyword))), true);
        }
        if (FormerProvinces.Find(provinceKey) is { } former)
        {
            var (id, centre, metres) = (former.ProvinceId, Geo.Point(former.Lat, former.Lng), FormerProvinces.RadiusKm * 1000);
            return new(query.Where(p => (p.ProvinceId == id && p.Location.IsWithinDistance(centre, metres)) || p.SearchName.Contains(keyword)
                                        || (p.SearchAliases != null && p.SearchAliases.Contains(keyword))
                                        || (p.SearchAddress != null && p.SearchAddress.Contains(keyword))), true);
        }

        var list = provinces.Select(p => (p.Id, p.Name)).ToList();

        // "khu du lịch" / "KDL" (chốt 12/12/2026): places named as a tourist area, not every name with "du lịch"
        // ("Nhà nghỉ Du Lịch"), nor restaurants and cafés. The rest of the query is an area or a name.
        if (PlaceKeyword.TouristAreaRest(raw) is { } rest)
        {
            var spots = query.Where(p => p.Category.Code != "food" && p.Category.Code != "cafe"
                && ((" " + p.SearchName + " ").Contains(" khu du lich ") || (" " + p.SearchName + " ").Contains(" kdl ")
                    || (p.SearchAliases != null && ((" " + p.SearchAliases + " ").Contains(" khu du lich ")
                                                   || (" " + p.SearchAliases + " ").Contains(" kdl ")))));
            if (rest.Length == 0) return new(spots, true);
            var restKey = TextNormalizer.ForSearch(rest);
            if (provinces.FirstOrDefault(p => PlaceKeyword.ProvinceKey(p.Name) == PlaceKeyword.ProvinceKey(restKey)) is { } inProvince)
            {
                var pid = inProvince.Id;
                return new(spots.Where(p => p.ProvinceId == pid || p.SearchName.Contains(restKey)), true);
            }
            if (TourV.Application.Ai.ChatContextDetector.DetectArea(rest, list) is { } spotArea)
            {
                // OR predicates, not Union: SQL Server cannot UNION geography columns.
                var aid = spotArea.ProvinceId;
                if (spotArea.Lat is not { } ay || spotArea.Lng is not { } ax || spotArea.RadiusKm <= 0)
                    return new(spots.Where(p => p.ProvinceId == aid || p.SearchName.Contains(restKey)), true);
                var (spotCentre, spotMetres) = (Geo.Point(ay, ax), spotArea.RadiusKm * 1000);
                return new(spots.Where(p => (p.ProvinceId == aid && p.Location.IsWithinDistance(spotCentre, spotMetres))
                                            || p.SearchName.Contains(restKey)), true);
            }
            return new(spots.Where(p => p.SearchName.Contains(restKey) || (p.SearchAliases != null && p.SearchAliases.Contains(restKey))), false);
        }

        var phrase = Text(query, keyword);
        var area = TourV.Application.Ai.ChatContextDetector.DetectArea(raw, list);
        var categories = TourV.Application.Ai.ChatContextDetector.DetectCategories(raw);
        if (area is null && categories.Count == 0) return new(phrase, false);
        var leftover = TourV.Application.Ai.ChatContextDetector.Leftover(raw, list);

        // The keyword is just an area ("Phú Quốc", "Sài Gòn", "Sa Pa"): places of that area, plus the phrase matches.
        if (area is not null && categories.Count == 0 && leftover.Length == 0)
        {
            var id = area.ProvinceId;
            if (area.Lat is not { } y || area.Lng is not { } x || area.RadiusKm <= 0)
                return new(query.Where(p => p.ProvinceId == id || p.SearchName.Contains(keyword)
                                            || (p.SearchAliases != null && p.SearchAliases.Contains(keyword))
                                            || (p.SearchAddress != null && p.SearchAddress.Contains(keyword))), true);
            var (centre, metres) = (Geo.Point(y, x), area.RadiusKm * 1000);
            return new(query.Where(p => (p.ProvinceId == id && p.Location.IsWithinDistance(centre, metres)) || p.SearchName.Contains(keyword)
                                        || (p.SearchAliases != null && p.SearchAliases.Contains(keyword))
                                        || (p.SearchAddress != null && p.SearchAddress.Contains(keyword))), true);
        }

        // Only a kind and/or an area ("nhà hàng Hà Nội", "homestay Sa Pa", "quán ăn"): places whose name matches come first
        // (ranking by name), then every place of that kind there, not only the one named "Nhà Hàng Ha Noi Xưa". Without an
        // area this holds for food, cafés and lodging only ("bảo tàng" alone keeps to museum names).
        if (categories.Count > 0 && leftover.Length == 0
            && (area is not null || categories.All(c => c is "food" or "cafe" or "lodging")))
        {
            if (area is null)
                return new(query.Where(p => categories.Contains(p.Category.Code) || p.SearchName.Contains(keyword)
                                            || (p.SearchAliases != null && p.SearchAliases.Contains(keyword))), false);
            var kid = area.ProvinceId;
            if (area.Lat is not { } ky || area.Lng is not { } kx || area.RadiusKm <= 0)
                return new(query.Where(p => (p.ProvinceId == kid && categories.Contains(p.Category.Code)) || p.SearchName.Contains(keyword)
                                            || (p.SearchAliases != null && p.SearchAliases.Contains(keyword))), false);
            var (kindCentre, kindMetres) = (Geo.Point(ky, kx), area.RadiusKm * 1000);
            return new(query.Where(p => (p.ProvinceId == kid && p.Location.IsWithinDistance(kindCentre, kindMetres)
                                         && categories.Contains(p.Category.Code))
                                        || p.SearchName.Contains(keyword)
                                        || (p.SearchAliases != null && p.SearchAliases.Contains(keyword))), false);
        }

        // "Kind + area + more words": only when the whole phrase finds nothing.
        if (await phrase.AnyAsync(ct)) return new(phrase, false);
        var scoped = area is null ? query : InArea(query, area.ProvinceId, area.Lat, area.Lng, area.RadiusKm);
        if (categories.Count > 0) scoped = scoped.Where(p => categories.Contains(p.Category.Code));
        // The rest of the words ("chợ" in "chợ Đà Lạt") must be whole words of the name: "cho" must not match "Chocolate".
        if (leftover.Length > 0)
        {
            var word = " " + leftover + " ";
            scoped = scoped.Where(p => (" " + p.SearchName + " ").Contains(word)
                                       || (p.SearchAliases != null && (" " + p.SearchAliases + " ").Contains(word)));
            // Typed with diacritics ("chợ"), the name must have them too: "chợ" is not "cho" ("cho thuê"). Places.Name is
            // accent-sensitive (Vietnamese_CI_AS).
            var plainLeft = leftover.Split(' ');
            foreach (var typed in raw.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                         .Where(w => w.Any(ch => ch > 127) && plainLeft.Contains(TextNormalizer.ForSearch(w))).Distinct().ToList())
                scoped = scoped.Where(p => p.Name.Contains(typed));
        }
        return new(scoped, area is not null && leftover.Length == 0);
    }

    public async Task<PagedResult<PlaceSummaryDto>> SearchAsync(PlaceSearchQuery q, CancellationToken ct)
    {
        var c = await ratings.GetMeanAsync(ct);
        const int m = BayesianRating.DefaultMinimumVotes;
        var query = Visible;

        var keyword = TextNormalizer.ForSearch(q.Q);
        var isArea = false;
        if (keyword.Length > 0) (query, isArea) = await MatchKeywordAsync(query, q.Q!, keyword, ct);
        // Ranking only: names (or other names) that contain the keyword come before matches on the address alone, and when it
        // is typed with diacritics, names with exactly those letters first ("phở" before "phố"; the column is accent sensitive).
        var exact = q.Q?.Trim() ?? "";
        var accented = exact.Any(ch => ch > 127);
        var byName = keyword.Length > 0 && !isArea;
        if (q.ProvinceId is { } provinceId) query = query.Where(p => p.ProvinceId == provinceId);
        if (q.CategoryId is { } categoryId) query = query.Where(p => p.CategoryId == categoryId);
        if (q.TagId is { } tagId) query = query.Where(p => p.Tags.Any(t => t.TagId == tagId));

        var origin = q.Lat is { } lat && q.Lng is { } lng ? Geo.Point(lat, lng) : null;
        if (origin is not null && q.RadiusKm is { } radius)
            query = query.Where(p => p.Location.IsWithinDistance(origin, radius * 1000));

        var total = await query.CountAsync(ct);

        // Bayesian score computed in SQL so it can be sorted on.
        var sort = q.Sort == PlaceSort.Relevance
            ? origin is not null && q.RadiusKm is not null ? PlaceSort.Distance : PlaceSort.Rating
            : q.Sort;
        if (sort == PlaceSort.Distance && origin is null) sort = PlaceSort.Rating;
        // Default order of the Khám phá list (no sort chosen, not "Gần tôi"): real photos first (official, then post photo,
        // then illustration, then none), then the Bayesian score and the number of reviews.
        var photosFirst = q.Sort == PlaceSort.Relevance && sort == PlaceSort.Rating;

        IOrderedQueryable<Place> ordered = sort switch
        {
            PlaceSort.Distance => query.OrderBy(p => p.Location.Distance(origin!)),
            PlaceSort.Name => query.OrderBy(p => p.SearchName),
            _ when photosFirst && byName => query
                .OrderByDescending(p => accented && p.Name.Contains(exact))
                .ThenByDescending(p => p.SearchName.StartsWith(keyword))
                .ThenByDescending(p => p.SearchName.Contains(keyword) || (p.SearchAliases != null && p.SearchAliases.Contains(keyword)))
                .ThenByDescending(p => p.CoverKind)
                .ThenByDescending(p => (p.RatingCount * p.RatingAverage + m * c) / (p.RatingCount + m))
                .ThenByDescending(p => p.RatingCount),
            _ when photosFirst => query
                .OrderByDescending(p => p.CoverKind)
                .ThenByDescending(p => (p.RatingCount * p.RatingAverage + m * c) / (p.RatingCount + m))
                .ThenByDescending(p => p.RatingCount)
                .ThenByDescending(p => p.Description != null),
            _ when byName => query
                .OrderByDescending(p => accented && p.Name.Contains(exact))
                .ThenByDescending(p => p.SearchName.StartsWith(keyword))
                .ThenByDescending(p => p.SearchName.Contains(keyword) || (p.SearchAliases != null && p.SearchAliases.Contains(keyword)))
                .ThenByDescending(p => (p.RatingCount * p.RatingAverage + m * c) / (p.RatingCount + m))
                .ThenByDescending(p => p.CoverKind),
            // Same score (e.g. no review yet): places with photos and a description first.
            _ => query.OrderByDescending(p => (p.RatingCount * p.RatingAverage + m * c) / (p.RatingCount + m))
                .ThenByDescending(p => p.CoverKind)
                .ThenByDescending(p => p.Description != null),
        };

        // Page the ranked keys before loading names, images and spatial values.
        var pageIds = await ordered.ThenBy(p => p.Id)
            .Skip((q.Page - 1) * q.Size).Take(q.Size)
            .Select(p => p.Id).ToListAsync(ct);
        var rows = await Visible.Where(p => pageIds.Contains(p.Id))
            .Select(p => new
            {
                p.Id, p.Name, p.CategoryId, CategoryName = p.Category.Name, p.ProvinceId,
                ProvinceName = p.Province != null ? p.Province.Name : null, p.Address,
                Lat = p.Location.Y, Lng = p.Location.X, p.RatingCount, p.RatingAverage,
                Thumbnail = p.CoverImageUrl, p.CoverKind,
            })
            .ToListAsync(ct);

        var rowsById = rows.ToDictionary(r => r.Id);
        var items = pageIds.Where(rowsById.ContainsKey).Select(id => rowsById[id]).Select(r => new PlaceSummaryDto(
                r.Id, r.Name, r.CategoryId, r.CategoryName, r.ProvinceId, r.ProvinceName, r.Address, r.Lat, r.Lng,
                PlaceMapping.Score(r.RatingCount, r.RatingAverage, c), r.RatingCount, r.Thumbnail,
                origin is null ? null : PlaceMapping.KmBetween(origin.Y, origin.X, r.Lat, r.Lng), r.CoverKind))
            .ToList();
        return new PagedResult<PlaceSummaryDto>(items, q.Page, q.Size, total);
    }

    public async Task<IReadOnlyList<PlaceMarkerDto>> MapAsync(PlaceMapQuery q, CancellationToken ct)
    {
        var c = await ratings.GetMeanAsync(ct);
        var box = Geo.Factory.CreatePolygon(
        [
            new(q.MinLng, q.MinLat), new(q.MaxLng, q.MinLat), new(q.MaxLng, q.MaxLat), new(q.MinLng, q.MaxLat), new(q.MinLng, q.MinLat),
        ]);
        box = (NetTopologySuite.Geometries.Polygon)Geo.OrientForGeography(box);

        var query = Visible.Where(p => p.Location.Intersects(box));
        var keyword = TextNormalizer.ForSearch(q.Q);
        var isArea = false;
        if (keyword.Length > 0) (query, isArea) = await MatchKeywordAsync(query, q.Q!, keyword, ct);
        // Ranking only: names (or other names) that contain the keyword come before matches on the address alone, and when it
        // is typed with diacritics, names with exactly those letters first ("phở" before "phố"; the column is accent sensitive).
        var exact = q.Q?.Trim() ?? "";
        var accented = exact.Any(ch => ch > 127);
        var byName = keyword.Length > 0 && !isArea;
        if (q.ProvinceId is { } provinceId) query = query.Where(p => p.ProvinceId == provinceId);
        if (q.CategoryId is { } categoryId) query = query.Where(p => p.CategoryId == categoryId);

        const int m = BayesianRating.DefaultMinimumVotes;
        var rows = await query
            .OrderByDescending(p => byName && accented && p.Name.Contains(exact))
            .ThenByDescending(p => byName && p.SearchName.StartsWith(keyword))
            .ThenByDescending(p => (p.RatingCount * p.RatingAverage + m * c) / (p.RatingCount + m))
            .Take(q.Limit)
            .Select(p => new { p.Id, p.Name, p.CategoryId, Lat = p.Location.Y, Lng = p.Location.X, p.RatingCount, p.RatingAverage })
            .ToListAsync(ct);
        return rows.Select(r => new PlaceMarkerDto(r.Id, r.Name, r.CategoryId, r.Lat, r.Lng, PlaceMapping.Score(r.RatingCount, r.RatingAverage, c)))
            .ToList();
    }

    public async Task<PlaceDetailDto> GetAsync(Guid id, Guid? currentUserId, CancellationToken ct)
    {
        var p = await Visible.Where(x => x.Id == id)
            .Select(x => new
            {
                x.Id, x.Name, x.Description, x.Address, Lat = x.Location.Y, Lng = x.Location.X,
                x.CategoryId, CategoryName = x.Category.Name, x.ProvinceId,
                ProvinceName = x.Province != null ? x.Province.Name : null,
                x.IsOutdoor, x.OpeningHours, x.OpeningHoursText, x.RatingCount, x.RatingAverage, x.Source,
                x.CoverImageUrl, x.CoverKind, x.CoverAttribution, x.CoverSourceUrl,
                Images = x.Images.OrderBy(i => i.DisplayOrder)
                    .Select(i => new PlaceImageDto(i.Id, i.Url, i.Attribution, i.SourceUrl)).ToList(),
                Tags = x.Tags.OrderBy(t => t.Tag.DisplayOrder).Select(t => new TagDto(t.Tag.Id, t.Tag.Code, t.Tag.Name)).ToList(),
            })
            .FirstOrDefaultAsync(ct)
            ?? throw AppException.NotFound(Messages.PlaceNotFound);

        var distribution = await db.Reviews.AsNoTracking().Where(r => r.PlaceId == id)
            .GroupBy(r => r.Rating).Select(g => new { Rating = g.Key, Count = g.Count() }).ToListAsync(ct);
        var counts = Enumerable.Range(1, 5).Select(s => distribution.FirstOrDefault(d => d.Rating == s)?.Count ?? 0).ToList();

        var latest = await ReviewQueries.Project(db, db.Reviews.AsNoTracking().Where(r => r.PlaceId == id), currentUserId)
            .Take(LatestReviewCount).ToListAsync(ct);
        ReviewDto? mine = null;
        if (currentUserId is { } uid)
            mine = latest.FirstOrDefault(r => r.UserId == uid)
                   ?? await ReviewQueries.Project(db, db.Reviews.AsNoTracking().Where(r => r.PlaceId == id && r.UserId == uid), uid)
                       .FirstOrDefaultAsync(ct);

        var c = await ratings.GetMeanAsync(ct);
        var today = TourV.Domain.Journal.CheckInRules.LocalDate(clock.GetUtcNow().UtcDateTime);
        var visits = currentUserId is { } me
            ? await db.CheckIns.Where(x => x.UserId == me && x.PlaceId == id).Select(x => x.LocalDate).ToListAsync(ct)
            : [];
        return new PlaceDetailDto(
            p.Id, p.Name, p.Description, p.Address, p.Lat, p.Lng, p.CategoryId, p.CategoryName, p.ProvinceId, p.ProvinceName,
            p.IsOutdoor, PlaceMapping.ToDto(p.OpeningHours, p.OpeningHoursText, VietnamTime.Now(clock)), p.Images, p.Tags,
            PlaceMapping.Score(p.RatingCount, p.RatingAverage, c), PlaceMapping.RoundRating(p.RatingAverage), p.RatingCount,
            counts, mine, latest, p.Source.ToString().ToLowerInvariant(), visits.Contains(today), visits.Count,
            p.CoverImageUrl is null ? null : new PlaceCoverDto(p.CoverImageUrl, p.CoverKind, p.CoverAttribution, p.CoverSourceUrl));
    }

    public async Task<IReadOnlyList<TagDto>> GetTagsAsync(CancellationToken ct) =>
        await db.Tags.AsNoTracking().OrderBy(t => t.DisplayOrder).Select(t => new TagDto(t.Id, t.Code, t.Name)).ToListAsync(ct);
}

internal static class ReviewQueries
{
    /// <summary>Reviews joined with their author, newest first (ordered before projecting so EF can translate it).</summary>
    public static IQueryable<ReviewDto> Project(IAppDbContext db, IQueryable<Review> reviews, Guid? currentUserId) =>
        from r in reviews
        join u in db.Users on r.UserId equals u.Id
        orderby r.CreatedAt descending, r.Id descending
        select new ReviewDto(r.Id, r.UserId, u.FullName, u.AvatarUrl, r.Rating, r.Content, r.CreatedAt, r.UpdatedAt,
            currentUserId != null && r.UserId == currentUserId,
            db.CheckIns.Any(c => c.UserId == r.UserId && c.PlaceId == r.PlaceId));
}
