using Microsoft.EntityFrameworkCore;
using TourV.Application.Abstractions;
using TourV.Application.Common;
using TourV.Domain.Places;

namespace TourV.Application.Places;

/// <summary>DD04: one review per user per place, editable. The place keeps a denormalised count/average.</summary>
public interface IReviewService
{
    Task<CursorPage<ReviewDto>> ListAsync(Guid placeId, string? cursor, int limit, Guid? currentUserId, CancellationToken ct);
    Task<ReviewDto> UpsertMineAsync(Guid placeId, Guid userId, UpsertReviewRequest request, CancellationToken ct);
    Task DeleteMineAsync(Guid placeId, Guid userId, CancellationToken ct);
    /// <summary>QT03: recompute the rating after a review was removed by moderation.</summary>
    Task RecomputeAsync(Guid placeId, CancellationToken ct);
}

public sealed class ReviewService(IAppDbContext db, IGlobalRatingProvider ratings) : IReviewService
{
    public const int MaxLimit = 50;

    public async Task<CursorPage<ReviewDto>> ListAsync(Guid placeId, string? cursor, int limit, Guid? currentUserId, CancellationToken ct)
    {
        limit = Math.Clamp(limit, 1, MaxLimit);
        if (!await db.Places.AnyAsync(p => p.Id == placeId && p.Status == PlaceStatus.Approved && !p.Category.IsEmergency, ct))
            throw AppException.NotFound(Messages.PlaceNotFound);

        var reviews = db.Reviews.AsNoTracking().Where(r => r.PlaceId == placeId);
        if (Cursor.Decode(cursor) is { } c)
            reviews = reviews.Where(r => r.CreatedAt < c.CreatedAt || (r.CreatedAt == c.CreatedAt && r.Id.CompareTo(c.Id) < 0));

        var page = await ReviewQueries.Project(db, reviews, currentUserId)
            .Take(limit + 1).ToListAsync(ct);

        var hasMore = page.Count > limit;
        if (hasMore) page.RemoveAt(limit);
        var next = hasMore ? new Cursor(page[^1].CreatedAt, page[^1].Id).Encode() : null;
        return new CursorPage<ReviewDto>(page, next);
    }

    public async Task<ReviewDto> UpsertMineAsync(Guid placeId, Guid userId, UpsertReviewRequest request, CancellationToken ct)
    {
        var place = await db.Places.FirstOrDefaultAsync(p => p.Id == placeId, ct)
            ?? throw AppException.NotFound(Messages.PlaceNotFound);
        // Emergency facilities (hospital, police, fuel) are for SOS only: no reviews.
        if (place.Status != PlaceStatus.Approved || await db.Categories.AnyAsync(c => c.Id == place.CategoryId && c.IsEmergency, ct))
            throw AppException.BadRequest("place_not_reviewable", Messages.PlaceNotReviewable);

        var review = await db.Reviews.FirstOrDefaultAsync(r => r.PlaceId == placeId && r.UserId == userId, ct);
        var isNew = review is null;
        if (review is null)
        {
            review = new Review { PlaceId = placeId, UserId = userId };
            db.Reviews.Add(review);
        }
        review.Rating = request.Rating;
        review.Content = PlaceMapping.Trimmed(request.Content);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException) when (isNew)
        {
            // Two requests at the same time: the unique index (UserId, PlaceId) kept only one row.
            throw AppException.Conflict("review_conflict", Messages.ReviewConflict);
        }

        await RefreshAggregateAsync(place, ct);
        return await ReviewQueries.Project(db, db.Reviews.AsNoTracking().Where(r => r.Id == review.Id), userId).FirstAsync(ct);
    }

    public async Task DeleteMineAsync(Guid placeId, Guid userId, CancellationToken ct)
    {
        var review = await db.Reviews.FirstOrDefaultAsync(r => r.PlaceId == placeId && r.UserId == userId, ct)
            ?? throw AppException.NotFound(Messages.ReviewNotFound);
        db.Reviews.Remove(review);
        await db.SaveChangesAsync(ct);

        var place = await db.Places.FirstAsync(p => p.Id == placeId, ct);
        await RefreshAggregateAsync(place, ct);
    }

    public async Task RecomputeAsync(Guid placeId, CancellationToken ct)
    {
        var place = await db.Places.IgnoreQueryFilters().FirstOrDefaultAsync(p => p.Id == placeId, ct);
        if (place is not null) await RefreshAggregateAsync(place, ct);
    }

    /// <summary>Recompute count/average from the reviews table (simple and always correct).</summary>
    private async Task RefreshAggregateAsync(Place place, CancellationToken ct)
    {
        var stats = await db.Reviews.Where(r => r.PlaceId == place.Id)
            .GroupBy(_ => 1)
            .Select(g => new { Count = g.Count(), Average = g.Average(r => (double)r.Rating) })
            .FirstOrDefaultAsync(ct);
        place.RatingCount = stats?.Count ?? 0;
        place.RatingAverage = stats?.Average ?? 0;
        await db.SaveChangesAsync(ct);
        ratings.Invalidate();
    }
}
