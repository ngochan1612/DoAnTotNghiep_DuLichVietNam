using Microsoft.EntityFrameworkCore;
using TourV.Application.Abstractions;
using TourV.Application.Common;
using TourV.Domain.Common;
using TourV.Domain.Social;
using TourV.Domain.Users;

namespace TourV.Application.Social;

/// <summary>Visibility rules and turning Post rows into PostDto (batched queries, no N+1).</summary>
public static class PostQueries
{
    /// <summary>
    /// Public: everyone. Followers: the author's followers. Private: only the author.
    /// Posts hidden by moderation are only visible to their author.
    /// </summary>
    public static IQueryable<Post> VisibleTo(this IQueryable<Post> posts, IAppDbContext db, Guid? viewer)
    {
        if (viewer is not { } me) return posts.Where(p => p.Visibility == Visibility.Public && !p.IsHidden);
        var blocked = BlockedWith(db, me);
        return posts.Where(p => p.AuthorId == me
                                || (!p.IsHidden && !blocked.Contains(p.AuthorId) && (p.Visibility == Visibility.Public
                                    || (p.Visibility == Visibility.Followers
                                        && db.Follows.Any(f => f.FollowerId == me && f.FolloweeId == p.AuthorId)))));
    }

    /// <summary>XH09: users I blocked and users who blocked me (each side stops seeing the other).</summary>
    public static IQueryable<Guid> BlockedWith(IAppDbContext db, Guid me) =>
        db.UserBlocks.Where(b => b.BlockerId == me).Select(b => b.BlockedId)
            .Concat(db.UserBlocks.Where(b => b.BlockedId == me).Select(b => b.BlockerId));

    public static IQueryable<Post> Before(this IQueryable<Post> posts, Cursor? cursor) =>
        cursor is { } c
            ? posts.Where(p => p.CreatedAt < c.CreatedAt || (p.CreatedAt == c.CreatedAt && p.Id.CompareTo(c.Id) < 0))
            : posts;

    public static IOrderedQueryable<Post> Newest(this IQueryable<Post> posts) =>
        posts.OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id);

    public static UserSummaryDto Summary(User u) =>
        new(u.Id, u.IsDeleted ? User.DeletedDisplayName : u.FullName, u.IsDeleted ? null : u.AvatarUrl);

    public static async Task<Dictionary<Guid, UserSummaryDto>> UsersAsync(IAppDbContext db, IEnumerable<Guid> ids, CancellationToken ct)
    {
        var list = ids.Distinct().ToList();
        return await db.Users.AsNoTracking().Where(u => list.Contains(u.Id))
            .Select(u => new UserSummaryDto(u.Id, u.IsDeleted ? User.DeletedDisplayName : u.FullName, u.IsDeleted ? null : u.AvatarUrl))
            .ToDictionaryAsync(u => u.Id, ct);
    }

    /// <summary>Loads places, images, hashtags, authors and reactions for a page of posts in a few queries.</summary>
    public static async Task<List<PostDto>> ToDtosAsync(IAppDbContext db, IReadOnlyList<Post> posts, Guid? viewer, CancellationToken ct)
    {
        if (posts.Count == 0) return [];
        var ids = posts.Select(p => p.Id).ToList();

        var places = (await (from pp in db.PostPlaces.AsNoTracking()
                             join pl in db.Places.IgnoreQueryFilters() on pp.PlaceId equals pl.Id
                             where ids.Contains(pp.PostId)
                             orderby pp.Order
                             select new { pp.PostId, Dto = new PostPlaceDto(pl.Id, pl.Name, pl.Province != null ? pl.Province.Name : null) })
                .ToListAsync(ct))
            .ToLookup(x => x.PostId, x => x.Dto);
        var images = (await db.PostImages.AsNoTracking().Where(i => ids.Contains(i.PostId)).OrderBy(i => i.Order)
                .Select(i => new { i.PostId, Dto = new PostImageDto(i.Url, i.Width, i.Height) }).ToListAsync(ct))
            .ToLookup(x => x.PostId, x => x.Dto);
        var tags = (await db.PostHashtags.AsNoTracking().Where(h => ids.Contains(h.PostId))
                .Select(h => new { h.PostId, h.Hashtag.Display }).ToListAsync(ct))
            .ToLookup(x => x.PostId, x => x.Display);
        var mine = viewer is { } me
            ? await db.Likes.AsNoTracking().Where(l => l.UserId == me && ids.Contains(l.PostId))
                .ToDictionaryAsync(l => l.PostId, l => l.Reaction, ct)
            : [];
        var saved = viewer is { } reader
            ? (await db.SavedPosts.AsNoTracking().Where(s => s.UserId == reader && ids.Contains(s.PostId)).Select(s => s.PostId)
                .ToListAsync(ct)).ToHashSet()
            : [];
        // XH03: how many of each reaction a post got, to show its most given ones next to the total
        var reactionCounts = (await db.Likes.AsNoTracking().Where(l => ids.Contains(l.PostId))
                .GroupBy(l => new { l.PostId, l.Reaction })
                .Select(g => new { g.Key.PostId, g.Key.Reaction, Count = g.Count() }).ToListAsync(ct))
            .ToLookup(x => x.PostId, x => (x.Reaction, x.Count));
        var authors = await UsersAsync(db, posts.Select(p => p.AuthorId), ct);
        // ST06: a shared itinerary is shown only while it stays public
        var itineraryIds = posts.Where(p => p.ItineraryId != null).Select(p => p.ItineraryId!.Value).Distinct().ToList();
        var itineraries = itineraryIds.Count == 0
            ? new Dictionary<Guid, PostItineraryDto>()
            : await db.Itineraries.AsNoTracking().Where(i => itineraryIds.Contains(i.Id) && i.IsPublic)
                .Select(i => new PostItineraryDto(i.Id, i.Title, i.StartDate, i.Days.Count, i.Days.SelectMany(d => d.Items).Count()))
                .ToDictionaryAsync(i => i.Id, ct);

        return posts.Select(p => new PostDto(
            p.Id, authors.GetValueOrDefault(p.AuthorId) ?? new UserSummaryDto(p.AuthorId, User.DeletedDisplayName, null),
            p.Content, p.Visibility, p.CreatedAt, p.UpdatedAt,
            places[p.Id].ToList(), images[p.Id].ToList(), tags[p.Id].ToList(),
            p.LikeCount, p.CommentCount, p.ShareCount, mine.ContainsKey(p.Id), p.AuthorId == viewer,
            p.VideoUrl is null ? null : new PostVideoDto(p.VideoUrl, p.VideoDurationSeconds ?? 0, p.VideoWidth ?? 0, p.VideoHeight ?? 0),
            p.ItineraryId is { } iid ? itineraries.GetValueOrDefault(iid) : null,
            mine.TryGetValue(p.Id, out var reaction) ? reaction : null,
            Reactions.Top(reactionCounts[p.Id]),
            saved.Contains(p.Id),
            p.WeatherIcon is null || p.WeatherTemperature is null
                ? null
                : new PostWeatherDto(p.WeatherIcon, p.WeatherTemperature.Value, p.WeatherDescription ?? string.Empty))).ToList();
    }

    /// <summary>Reads limit + 1 rows to know whether there is a next page.</summary>
    public static async Task<CursorPage<PostDto>> PageAsync(IAppDbContext db, IQueryable<Post> query, string? cursor, int limit,
        Guid? viewer, CancellationToken ct)
    {
        limit = Math.Clamp(limit, 1, 50);
        var rows = await query.Before(Cursor.Decode(cursor)).Newest().Take(limit + 1).AsNoTracking().ToListAsync(ct);
        var hasMore = rows.Count > limit;
        if (hasMore) rows.RemoveAt(limit);
        var items = await ToDtosAsync(db, rows, viewer, ct);
        return new CursorPage<PostDto>(items, hasMore ? new Cursor(rows[^1].CreatedAt, rows[^1].Id).Encode() : null);
    }
}
