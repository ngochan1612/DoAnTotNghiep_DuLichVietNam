using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using TourV.Application.Abstractions;
using TourV.Application.Lookups;
using TourV.Domain.Common;
using TourV.Domain.Places;

namespace TourV.Application.Places;

/// <summary>C in the Bayesian average: the mean rating over all reviews, cached for a few minutes.</summary>
public interface IGlobalRatingProvider
{
    Task<double> GetMeanAsync(CancellationToken ct);
    void Invalidate();
}

public sealed class GlobalRatingProvider(IAppDbContext db, IMemoryCache cache) : IGlobalRatingProvider
{
    /// <summary>Used while the system has no review at all.</summary>
    public const double DefaultMean = 3.5;
    private const string CacheKey = "ratings:global-mean";

    public async Task<double> GetMeanAsync(CancellationToken ct)
    {
        if (cache.TryGetValue(CacheKey, out double mean)) return mean;
        var value = await db.Reviews.AsNoTracking()
            .Where(r => !r.Place.IsDeleted && r.Place.Status == PlaceStatus.Approved)
            .AverageAsync(r => (double?)r.Rating, ct);
        mean = value ?? DefaultMean;
        cache.Set(CacheKey, mean, TimeSpan.FromMinutes(5));
        return mean;
    }

    public void Invalidate() => cache.Remove(CacheKey);
}

/// <summary>Province from coordinates: Provinces.Boundary.Contains(point). Null when no province matches.</summary>
public interface IProvinceLocator
{
    Task<ProvinceDto?> LocateAsync(double latitude, double longitude, CancellationToken ct);
}

public sealed class ProvinceLocator(IAppDbContext db) : IProvinceLocator
{
    public async Task<ProvinceDto?> LocateAsync(double latitude, double longitude, CancellationToken ct)
    {
        var point = Geo.Point(latitude, longitude);
        return await db.Provinces.AsNoTracking()
            .Where(p => p.Boundary != null && p.Boundary.Intersects(point))
            .Select(p => new ProvinceDto(p.Id, p.Name, p.Code))
            .FirstOrDefaultAsync(ct);
    }
}
