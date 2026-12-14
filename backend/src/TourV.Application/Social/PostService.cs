using FluentValidation;
using Microsoft.EntityFrameworkCore;
using TourV.Application.Abstractions;
using TourV.Application.Common;
using TourV.Application.Users;
using TourV.Domain.Common;
using TourV.Domain.Places;
using TourV.Domain.Social;
using TourV.Domain.Users;

namespace TourV.Application.Social;

/// <summary>XH01 posts, XH02 feed, XH03 likes and shares, XH05 hashtags, posts of a place (DD03) or a user (XH04).</summary>
public interface IPostService
{
    Task<PostDto> CreateAsync(Guid authorId, CreatePostRequest request, CancellationToken ct);
    Task<PostDto> UpdateAsync(Guid userId, Guid postId, UpdatePostRequest request, CancellationToken ct);
    Task DeleteAsync(Guid userId, Guid postId, CancellationToken ct);
    Task<PostDto> GetAsync(Guid postId, Guid? viewer, CancellationToken ct);
    Task<CursorPage<FeedItemDto>> FeedAsync(Guid? viewer, FeedMode mode, string? cursor, int limit, CancellationToken ct);
    Task<CursorPage<PostDto>> ByUserAsync(Guid userId, Guid? viewer, string? cursor, int limit, CancellationToken ct);
    Task<CursorPage<FeedItemDto>> SharesByUserAsync(Guid userId, Guid? viewer, string? cursor, int limit, CancellationToken ct);
    Task<CursorPage<PostDto>> ByPlaceAsync(Guid placeId, Guid? viewer, string? cursor, int limit, CancellationToken ct);
    Task<CursorPage<PostDto>> ByHashtagAsync(string tag, Guid? viewer, string? cursor, int limit, CancellationToken ct);
    Task<IReadOnlyList<HashtagDto>> SearchHashtagsAsync(string? q, CancellationToken ct);
    Task<PostDto> LikeAsync(Guid userId, Guid postId, Reaction reaction, CancellationToken ct);
    Task<PostDto> UnlikeAsync(Guid userId, Guid postId, CancellationToken ct);
    Task<PostDto> ShareAsync(Guid userId, Guid postId, ShareRequest request, CancellationToken ct);
    Task<PostDto> SaveAsync(Guid userId, Guid postId, CancellationToken ct);
    Task UnsaveAsync(Guid userId, Guid postId, CancellationToken ct);
    Task<CursorPage<PostDto>> SavedAsync(Guid userId, string? cursor, int limit, CancellationToken ct);
    Task DeleteShareAsync(Guid userId, Guid shareId, CancellationToken ct);
}

public sealed class PostService(IAppDbContext db, IMediaStorage media, INotificationService notifications,
    TourV.Application.Places.IPlaceCoverService covers, TourV.Application.Places.IWeatherService weather) : IPostService
{
    public async Task<PostDto> CreateAsync(Guid authorId, CreatePostRequest request, CancellationToken ct)
    {
        var placeIds = request.PlaceIds.Distinct().ToList();
        await EnsurePlacesAsync(placeIds, ct);
        var images = request.Images ?? [];
        if (images.Any(i => !media.IsOwnUrl(i.Url)))
            throw AppException.Validation(new Dictionary<string, string[]> { ["images"] = [Messages.PostImageInvalid] });
        // XH08: only a video uploaded through the API (checked for length, location removed) can be attached
        if (request.Video is { } v && !media.IsOwnUrl(v.Url))
            throw AppException.Validation(new Dictionary<string, string[]> { ["video"] = [Messages.PostVideoInvalid] });

        // ST06: only a public itinerary can be shared (others could not open it)
        if (request.ItineraryId is { } itineraryId && !await db.Itineraries.AnyAsync(i => i.Id == itineraryId && i.IsPublic, ct))
            throw AppException.Validation(new Dictionary<string, string[]> { ["itineraryId"] = [Messages.ItineraryNotPublic] });

        var visibility = request.Visibility ?? (await AccountService.GetPrivacyAsync(db, authorId, ct)).DefaultPostVisibility;
        var post = new Post
        {
            AuthorId = authorId, Content = (request.Content ?? string.Empty).Trim(), Visibility = visibility,
            VideoUrl = request.Video?.Url,
            VideoDurationSeconds = request.Video is null ? null : Math.Clamp(request.Video.DurationSeconds, 1, 60),
            VideoWidth = request.Video?.Width, VideoHeight = request.Video?.Height,
            ItineraryId = request.ItineraryId,
        };
        post.Places.AddRange(placeIds.Select((id, i) => new PostPlace { PostId = post.Id, PlaceId = id, Order = i }));
        post.Images.AddRange(images.Select((img, i) => new PostImage { PostId = post.Id, Url = img.Url, Width = img.Width, Height = img.Height, Order = i }));
        await SetHashtagsAsync(post, ct);
        if (request.AddWeather) await TagWeatherAsync(post, placeIds[0], ct);

        db.Posts.Add(post);
        await db.SaveChangesAsync(ct);
        // The newest public post photo becomes the cover of a tagged place that has no official photo.
        if (post.Images.Count > 0) await covers.RefreshAsync(placeIds, ct);
        return await GetAsync(post.Id, authorId, ct);
    }

    public async Task<PostDto> UpdateAsync(Guid userId, Guid postId, UpdatePostRequest request, CancellationToken ct)
    {
        var post = await db.Posts.Include(p => p.Hashtags).Include(p => p.Images).FirstOrDefaultAsync(p => p.Id == postId, ct)
                   ?? throw AppException.NotFound(Messages.PostNotFound);
        if (post.AuthorId != userId) throw AppException.Forbidden("not_owner", Messages.NotYourContent);
        var content = (request.Content ?? string.Empty).Trim();
        if (content.Length == 0 && post.Images.Count == 0 && post.VideoUrl is null)
            throw AppException.Validation(new Dictionary<string, string[]> { ["content"] = [Messages.PostContentRequired] });
        post.Content = content;
        if (!request.KeepWeather)
        {
            post.WeatherIcon = null;
            post.WeatherTemperature = null;
            post.WeatherDescription = null;
        }
        var visibilityChanged = post.Visibility != request.Visibility;
        post.Visibility = request.Visibility;
        await SetHashtagsAsync(post, ct);
        await db.SaveChangesAsync(ct);
        // A photo stops being a place cover as soon as its post is no longer public.
        if (visibilityChanged && post.Images.Count > 0) await covers.RefreshForPostAsync(post.Id, ct);
        return await GetAsync(post.Id, userId, ct);
    }

    /// <summary>
    /// Weather tag: the current forecast slot at the place. When the forecast is unavailable (no OpenWeather key, outage)
    /// the post is published without the tag rather than failing.
    /// </summary>
    private async Task TagWeatherAsync(Post post, Guid placeId, CancellationToken ct)
    {
        try
        {
            var now = (await weather.GetForPlaceAsync(placeId, ct)).Now;
            post.WeatherIcon = now.Icon.Length <= 8 ? now.Icon : now.Icon[..8];
            post.WeatherTemperature = Math.Round(now.Temperature, 1);
            post.WeatherDescription = now.Description.Length <= Post.WeatherDescriptionMaxLength
                ? now.Description
                : now.Description[..Post.WeatherDescriptionMaxLength];
        }
        catch (AppException)
        {
            // no forecast: publish without the weather tag
        }
    }

    public async Task DeleteAsync(Guid userId, Guid postId, CancellationToken ct)
    {
        var post = await db.Posts.Include(p => p.Hashtags).FirstOrDefaultAsync(p => p.Id == postId, ct)
                   ?? throw AppException.NotFound(Messages.PostNotFound);
        if (post.AuthorId != userId) throw AppException.Forbidden("not_owner", Messages.NotYourContent);
        post.IsDeleted = true;
        var tagIds = post.Hashtags.Select(h => h.HashtagId).ToList();
        await db.SaveChangesAsync(ct);
        await db.Hashtags.Where(h => tagIds.Contains(h.Id))
            .ExecuteUpdateAsync(s => s.SetProperty(h => h.PostCount, h => h.PostCount > 0 ? h.PostCount - 1 : 0), ct);
        await covers.RefreshForPostAsync(post.Id, ct);
    }

    public async Task<PostDto> GetAsync(Guid postId, Guid? viewer, CancellationToken ct)
    {
        var post = await db.Posts.AsNoTracking().VisibleTo(db, viewer).FirstOrDefaultAsync(p => p.Id == postId, ct)
                   ?? throw AppException.NotFound(Messages.PostNotFound);
        return (await PostQueries.ToDtosAsync(db, [post], viewer, ct))[0];
    }

    /// <summary>
    /// XH02. Following: my posts, posts of people I follow and posts they shared, newest first.
    /// Explore (also for guests): recent public posts.
    /// </summary>
    public async Task<CursorPage<FeedItemDto>> FeedAsync(Guid? viewer, FeedMode mode, string? cursor, int limit, CancellationToken ct)
    {
        limit = Math.Clamp(limit, 1, 50);
        var c = Cursor.Decode(cursor);
        if (mode == FeedMode.Explore || viewer is null)
        {
            // explore: public posts; a signed-in user does not see users blocked either way (XH09)
            var page = await PostQueries.PageAsync(db, db.Posts.VisibleTo(db, viewer).Where(p => p.Visibility == Visibility.Public), cursor, limit,
                viewer, ct);
            return new CursorPage<FeedItemDto>(page.Items.Select(p => new FeedItemDto($"p:{p.Id}", p, null)).ToList(), page.NextCursor);
        }

        var me = viewer.Value;
        var followees = db.Follows.Where(f => f.FollowerId == me).Select(f => f.FolloweeId);
        var posts = await db.Posts.AsNoTracking().VisibleTo(db, me)
            .Where(p => p.AuthorId == me || followees.Contains(p.AuthorId))
            .Before(c).Newest().Take(limit + 1).ToListAsync(ct);

        var sharesQuery = db.Shares.AsNoTracking()
            .Where(s => followees.Contains(s.UserId) && s.Visibility != Visibility.Private && !PostQueries.BlockedWith(db, me).Contains(s.UserId))
            .Where(s => db.Posts.VisibleTo(db, me).Any(p => p.Id == s.PostId));
        if (c is { } cc)
            sharesQuery = sharesQuery.Where(s => s.CreatedAt < cc.CreatedAt || (s.CreatedAt == cc.CreatedAt && s.Id.CompareTo(cc.Id) < 0));
        var shares = await sharesQuery.OrderByDescending(s => s.CreatedAt).ThenByDescending(s => s.Id).Take(limit + 1).ToListAsync(ct);

        var merged = posts.Select(p => (Time: p.CreatedAt, p.Id, Post: (Post?)p, Share: (Share?)null))
            .Concat(shares.Select(s => (Time: s.CreatedAt, s.Id, Post: (Post?)null, Share: (Share?)s)))
            .OrderByDescending(x => x.Time).ThenByDescending(x => x.Id)
            .ToList();
        var hasMore = merged.Count > limit;
        var pageItems = merged.Take(limit).ToList();

        var sharedPostIds = pageItems.Where(x => x.Share != null).Select(x => x.Share!.PostId).Distinct().ToList();
        var sharedPosts = await db.Posts.AsNoTracking().Where(p => sharedPostIds.Contains(p.Id)).ToListAsync(ct);
        var dtos = (await PostQueries.ToDtosAsync(db,
                pageItems.Where(x => x.Post != null).Select(x => x.Post!).Concat(sharedPosts).DistinctBy(p => p.Id).ToList(), me, ct))
            .ToDictionary(p => p.Id);
        var sharers = await PostQueries.UsersAsync(db, pageItems.Where(x => x.Share != null).Select(x => x.Share!.UserId), ct);

        var items = new List<FeedItemDto>();
        foreach (var x in pageItems)
        {
            if (x.Post is { } p) items.Add(new FeedItemDto($"p:{p.Id}", dtos[p.Id], null));
            else if (x.Share is { } s && dtos.TryGetValue(s.PostId, out var shared))
                items.Add(new FeedItemDto($"s:{s.Id}", shared, new SharedByDto(s.Id, sharers[s.UserId], s.Content, s.CreatedAt)));
        }
        var last = pageItems.LastOrDefault();
        return new CursorPage<FeedItemDto>(items, hasMore && last.Id != Guid.Empty ? new Cursor(last.Time, last.Id).Encode() : null);
    }

    public async Task<CursorPage<PostDto>> ByUserAsync(Guid userId, Guid? viewer, string? cursor, int limit, CancellationToken ct) =>
        await PostQueries.PageAsync(db, db.Posts.VisibleTo(db, viewer).Where(p => p.AuthorId == userId), cursor, limit, viewer, ct);

    /// <summary>
    /// Profile tab "Bài đăng lại": posts this user shared, newest share first. A share follows its own visibility
    /// (Public: everyone; Followers: people following the sharer; Private: the sharer only), nobody blocked either way sees it,
    /// and it shows only while the shared post itself is still visible to the viewer.
    /// </summary>
    public async Task<CursorPage<FeedItemDto>> SharesByUserAsync(Guid userId, Guid? viewer, string? cursor, int limit, CancellationToken ct)
    {
        limit = Math.Clamp(limit, 1, 50);
        var query = db.Shares.AsNoTracking().Where(s => s.UserId == userId);
        if (viewer is not { } me)
            query = query.Where(s => s.Visibility == Visibility.Public);
        else if (me != userId)
            query = query.Where(s => !PostQueries.BlockedWith(db, me).Contains(s.UserId)
                                     && (s.Visibility == Visibility.Public
                                         || (s.Visibility == Visibility.Followers
                                             && db.Follows.Any(f => f.FollowerId == me && f.FolloweeId == s.UserId))));
        var visiblePosts = db.Posts.VisibleTo(db, viewer);
        query = query.Where(s => visiblePosts.Any(p => p.Id == s.PostId));
        if (Cursor.Decode(cursor) is { } c)
            query = query.Where(s => s.CreatedAt < c.CreatedAt || (s.CreatedAt == c.CreatedAt && s.Id.CompareTo(c.Id) < 0));
        var shares = await query.OrderByDescending(s => s.CreatedAt).ThenByDescending(s => s.Id).Take(limit + 1).ToListAsync(ct);
        var hasMore = shares.Count > limit;
        if (hasMore) shares.RemoveAt(limit);

        var postIds = shares.Select(s => s.PostId).Distinct().ToList();
        var posts = await db.Posts.AsNoTracking().Where(p => postIds.Contains(p.Id)).ToListAsync(ct);
        var dtos = (await PostQueries.ToDtosAsync(db, posts, viewer, ct)).ToDictionary(p => p.Id);
        var sharers = await PostQueries.UsersAsync(db, shares.Select(s => s.UserId), ct);
        var items = shares.Where(s => dtos.ContainsKey(s.PostId))
            .Select(s => new FeedItemDto($"s:{s.Id}", dtos[s.PostId], new SharedByDto(s.Id, sharers[s.UserId], s.Content, s.CreatedAt)))
            .ToList();
        return new CursorPage<FeedItemDto>(items, hasMore ? new Cursor(shares[^1].CreatedAt, shares[^1].Id).Encode() : null);
    }

    public async Task<CursorPage<PostDto>> ByPlaceAsync(Guid placeId, Guid? viewer, string? cursor, int limit, CancellationToken ct) =>
        await PostQueries.PageAsync(db, db.Posts.VisibleTo(db, viewer).Where(p => p.Places.Any(pp => pp.PlaceId == placeId)),
            cursor, limit, viewer, ct);

    public async Task<CursorPage<PostDto>> ByHashtagAsync(string tag, Guid? viewer, string? cursor, int limit, CancellationToken ct)
    {
        var key = HashtagParser.Normalize(tag);
        return await PostQueries.PageAsync(db, db.Posts.VisibleTo(db, viewer).Where(p => p.Hashtags.Any(h => h.Hashtag.Tag == key)),
            cursor, limit, viewer, ct);
    }

    public async Task<IReadOnlyList<HashtagDto>> SearchHashtagsAsync(string? q, CancellationToken ct)
    {
        var key = HashtagParser.Normalize(q ?? string.Empty);
        var query = db.Hashtags.AsNoTracking().Where(h => h.PostCount > 0);
        if (key.Length > 0) query = query.Where(h => h.Tag.StartsWith(key));
        return await query.OrderByDescending(h => h.PostCount).ThenBy(h => h.Tag).Take(20)
            .Select(h => new HashtagDto(h.Tag, h.Display, h.PostCount)).ToListAsync(ct);
    }

    /// <summary>
    /// XH03: react to a post (a tap gives Like). Reacting again with another reaction changes it; the total stays the same
    /// and the author is notified only of the first reaction.
    /// </summary>
    public async Task<PostDto> LikeAsync(Guid userId, Guid postId, Reaction reaction, CancellationToken ct)
    {
        if (!Enum.IsDefined(reaction)) throw AppException.BadRequest("invalid_reaction", Messages.InvalidReaction);
        var post = await VisiblePostAsync(postId, userId, ct);
        var existing = await db.Likes.FirstOrDefaultAsync(l => l.UserId == userId && l.PostId == postId, ct);
        if (existing is not null)
        {
            if (existing.Reaction != reaction)
            {
                existing.Reaction = reaction;
                await db.SaveChangesAsync(ct);
            }
        }
        else
        {
            var like = new Like { UserId = userId, PostId = postId, Reaction = reaction };
            db.Likes.Add(like);
            try
            {
                await db.SaveChangesAsync(ct);
                await db.Posts.Where(p => p.Id == postId).ExecuteUpdateAsync(s => s.SetProperty(p => p.LikeCount, p => p.LikeCount + 1), ct);
                var actor = await ActorNameAsync(userId, ct);
                await notifications.NotifyAsync(new NotifyCommand(post.AuthorId, NotificationType.Like, Messages.NotifyReaction(actor, reaction),
                    userId, postId), ct);
            }
            catch (DbUpdateException)
            {
                // Double tap: the reaction already exists (primary key). Keep the one saved first.
                db.Likes.Entry(like).State = EntityState.Detached;
            }
        }
        return await GetAsync(postId, userId, ct);
    }

    public async Task<PostDto> UnlikeAsync(Guid userId, Guid postId, CancellationToken ct)
    {
        var removed = await db.Likes.Where(l => l.UserId == userId && l.PostId == postId).ExecuteDeleteAsync(ct);
        if (removed > 0)
            await db.Posts.IgnoreQueryFilters().Where(p => p.Id == postId)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.LikeCount, p => p.LikeCount > 0 ? p.LikeCount - 1 : 0), ct);
        return await GetAsync(postId, userId, ct);
    }

    /// <summary>Save a post the user can see, to read again later. Saving twice changes nothing.</summary>
    public async Task<PostDto> SaveAsync(Guid userId, Guid postId, CancellationToken ct)
    {
        await VisiblePostAsync(postId, userId, ct);
        if (!await db.SavedPosts.AnyAsync(s => s.UserId == userId && s.PostId == postId, ct))
        {
            var saved = new SavedPost { UserId = userId, PostId = postId };
            db.SavedPosts.Add(saved);
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                // Double tap: already saved (primary key).
                db.SavedPosts.Entry(saved).State = EntityState.Detached;
            }
        }
        return await GetAsync(postId, userId, ct);
    }

    /// <summary>Works even when the post can no longer be seen, so the list can always be cleaned up.</summary>
    public Task UnsaveAsync(Guid userId, Guid postId, CancellationToken ct) =>
        db.SavedPosts.Where(s => s.UserId == userId && s.PostId == postId).ExecuteDeleteAsync(ct);

    /// <summary>
    /// Saved posts, last saved first. Posts the user can no longer see (deleted, made private, hidden by moderation,
    /// blocked author) are left out.
    /// </summary>
    public async Task<CursorPage<PostDto>> SavedAsync(Guid userId, string? cursor, int limit, CancellationToken ct)
    {
        limit = Math.Clamp(limit, 1, 50);
        var visible = db.Posts.VisibleTo(db, userId);
        var query = db.SavedPosts.AsNoTracking().Where(s => s.UserId == userId && visible.Any(p => p.Id == s.PostId));
        if (Cursor.Decode(cursor) is { } c)
            query = query.Where(s => s.CreatedAt < c.CreatedAt || (s.CreatedAt == c.CreatedAt && s.PostId.CompareTo(c.Id) < 0));
        var rows = await query.OrderByDescending(s => s.CreatedAt).ThenByDescending(s => s.PostId).Take(limit + 1)
            .Select(s => new { s.PostId, s.CreatedAt }).ToListAsync(ct);
        var hasMore = rows.Count > limit;
        if (hasMore) rows.RemoveAt(limit);
        var ids = rows.Select(r => r.PostId).ToList();
        var posts = await db.Posts.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var items = await PostQueries.ToDtosAsync(db, ids.Where(posts.ContainsKey).Select(id => posts[id]).ToList(), userId, ct);
        return new CursorPage<PostDto>(items, hasMore ? new Cursor(rows[^1].CreatedAt, rows[^1].PostId).Encode() : null);
    }

    public async Task<PostDto> ShareAsync(Guid userId, Guid postId, ShareRequest request, CancellationToken ct)
    {
        var post = await VisiblePostAsync(postId, userId, ct);
        if (post.AuthorId == userId) throw AppException.BadRequest("cannot_share_own", Messages.CannotShareOwnPost);
        // Only public posts can be passed on: sharing must not widen who can see a followers-only post.
        if (post.Visibility != Visibility.Public) throw AppException.NotFound(Messages.PostNotFound);
        db.Shares.Add(new Share
        {
            UserId = userId, PostId = postId, Content = string.IsNullOrWhiteSpace(request.Content) ? null : request.Content.Trim(),
            Visibility = request.Visibility ?? Visibility.Public,
        });
        await db.SaveChangesAsync(ct);
        await db.Posts.Where(p => p.Id == postId).ExecuteUpdateAsync(s => s.SetProperty(p => p.ShareCount, p => p.ShareCount + 1), ct);
        var actor = await ActorNameAsync(userId, ct);
        await notifications.NotifyAsync(new NotifyCommand(post.AuthorId, NotificationType.Share, Messages.NotifyShare(actor), userId, postId), ct);
        return await GetAsync(postId, userId, ct);
    }

    public async Task DeleteShareAsync(Guid userId, Guid shareId, CancellationToken ct)
    {
        var share = await db.Shares.FirstOrDefaultAsync(s => s.Id == shareId, ct) ?? throw AppException.NotFound(Messages.PostNotFound);
        if (share.UserId != userId) throw AppException.Forbidden("not_owner", Messages.NotYourContent);
        db.Shares.Remove(share);
        await db.SaveChangesAsync(ct);
        await db.Posts.IgnoreQueryFilters().Where(p => p.Id == share.PostId)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.ShareCount, p => p.ShareCount > 0 ? p.ShareCount - 1 : 0), ct);
    }

    private async Task<Post> VisiblePostAsync(Guid postId, Guid viewer, CancellationToken ct) =>
        await db.Posts.AsNoTracking().VisibleTo(db, viewer).FirstOrDefaultAsync(p => p.Id == postId, ct)
        ?? throw AppException.NotFound(Messages.PostNotFound);

    private async Task<string> ActorNameAsync(Guid userId, CancellationToken ct) =>
        await db.Users.Where(u => u.Id == userId).Select(u => u.FullName).FirstAsync(ct);

    /// <summary>Business rule: a post is tagged with at least 1 approved place.</summary>
    private async Task EnsurePlacesAsync(IReadOnlyList<Guid> placeIds, CancellationToken ct)
    {
        if (placeIds.Count < Post.MinPlaces)
            throw AppException.Validation(new Dictionary<string, string[]> { ["placeIds"] = [Messages.PostNeedsPlace] });
        var approved = await db.Places.CountAsync(p => placeIds.Contains(p.Id) && p.Status == PlaceStatus.Approved && !p.Category.IsEmergency, ct);
        if (approved != placeIds.Count)
            throw AppException.Validation(new Dictionary<string, string[]> { ["placeIds"] = [Messages.PostPlaceNotApproved] });
    }

    private async Task SetHashtagsAsync(Post post, CancellationToken ct)
    {
        var parsed = HashtagParser.Parse(post.Content);
        var keys = parsed.Select(p => p.Key).ToList();
        var existing = await db.Hashtags.Where(h => keys.Contains(h.Tag)).ToDictionaryAsync(h => h.Tag, ct);

        foreach (var old in post.Hashtags.Where(ph => !existing.Values.Any(h => h.Id == ph.HashtagId)).ToList())
        {
            post.Hashtags.Remove(old);
            await db.Hashtags.Where(h => h.Id == old.HashtagId)
                .ExecuteUpdateAsync(s => s.SetProperty(h => h.PostCount, h => h.PostCount > 0 ? h.PostCount - 1 : 0), ct);
        }
        foreach (var (key, display) in parsed)
        {
            if (!existing.TryGetValue(key, out var tag))
            {
                tag = new Hashtag { Tag = key, Display = display };
                db.Hashtags.Add(tag);
            }
            if (post.Hashtags.Any(ph => ph.HashtagId == tag.Id)) continue;
            post.Hashtags.Add(new PostHashtag { PostId = post.Id, HashtagId = tag.Id, Hashtag = tag });
            tag.PostCount++;
        }
    }
}

internal sealed class CreatePostRequestValidator : AbstractValidator<CreatePostRequest>
{
    public CreatePostRequestValidator()
    {
        RuleFor(x => x).Must(x => !string.IsNullOrWhiteSpace(x.Content) || x.Images is { Count: > 0 } || x.Video is not null)
            .WithName("content").WithMessage(Messages.PostContentRequired);
        RuleFor(x => x.Video!.Url).NotEmpty().MaximumLength(500).When(x => x.Video is not null).WithName("video")
            .WithMessage(Messages.PostVideoInvalid);
        RuleFor(x => x.Content).MaximumLength(Post.ContentMaxLength).WithMessage(Messages.PostContentTooLong(Post.ContentMaxLength));
        RuleFor(x => x.PlaceIds).NotNull().Must(p => p.Count >= Post.MinPlaces).WithMessage(Messages.PostNeedsPlace)
            .Must(p => p.Distinct().Count() <= Post.MaxPlaces).WithMessage(Messages.PostTooManyPlaces(Post.MaxPlaces));
        RuleFor(x => x.Images).Must(i => i is null || i.Count <= Post.MaxImages).WithMessage(Messages.PostTooManyImages(Post.MaxImages));
        RuleFor(x => x.Visibility).IsInEnum().When(x => x.Visibility.HasValue);
    }
}

internal sealed class UpdatePostRequestValidator : AbstractValidator<UpdatePostRequest>
{
    public UpdatePostRequestValidator()
    {
        RuleFor(x => x.Content).MaximumLength(Post.ContentMaxLength).WithMessage(Messages.PostContentTooLong(Post.ContentMaxLength));
        RuleFor(x => x.Visibility).IsInEnum();
    }
}

internal sealed class ShareRequestValidator : AbstractValidator<ShareRequest>
{
    public ShareRequestValidator()
    {
        RuleFor(x => x.Content).MaximumLength(Share.ContentMaxLength);
        RuleFor(x => x.Visibility).IsInEnum().When(x => x.Visibility.HasValue);
    }
}
