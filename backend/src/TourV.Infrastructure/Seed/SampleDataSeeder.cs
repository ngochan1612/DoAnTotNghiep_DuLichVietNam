using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TourV.Domain.Common;
using TourV.Domain.Places;
using TourV.Domain.Social;
using TourV.Domain.Users;
using TourV.Infrastructure.Osm;
using TourV.Infrastructure.Persistence;

namespace TourV.Infrastructure.Seed;

/// <summary>data/seed/sample-posts.json: hand-written demo users and posts, with Wikimedia Commons photos.</summary>
public sealed class SamplePostsFile
{
    public const string FileName = "sample-posts.json";

    public sealed record Photo(string Key, string File, int Width, int Height, string Author, string License);
    /// <summary>Avatar: a key of <see cref="SeedAvatars"/> (CC0 / public-domain landscape or food photo).</summary>
    public sealed record SampleUser(string UserName, string FullName, string? Bio, List<string> Interests, string? Avatar = null);
    public sealed record PlaceRef(string Place, int? ProvinceId);
    public sealed record PlacePhoto(string Place, int? ProvinceId, string Photo);
    public sealed record Weather(string Icon, double Temperature, string Description);
    /// <summary>Author/License/File: the Wikimedia Commons file the MP4 transcode comes from, credited at the end of the post.</summary>
    public sealed record Video(string Url, int DurationSeconds, int Width, int Height, string? Author = null, string? License = null, string? File = null);
    /// <summary>A question from another sample account and, if given, the post author's reply (one level, like real comments).</summary>
    public sealed record SampleComment(string Author, string Text, string? Reply);
    /// <summary>Likes: how many accounts react to the post (sample accounts first, then demo accounts).</summary>
    public sealed record SamplePost(string Author, List<PlaceRef> Places, string Content, List<string> Hashtags, Weather? Weather,
        List<string> Photos, Video? Video, int Likes = 0, List<SampleComment>? Comments = null);

    /// <summary>At most this many seeded likes per post.</summary>
    public const int MaxLikes = 20;

    public List<Photo> Photos { get; init; } = [];
    public List<SampleUser> Users { get; init; } = [];
    public List<PlacePhoto> PlacePhotos { get; init; } = [];
    public List<SamplePost> Posts { get; init; } = [];

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public static SamplePostsFile Parse(string json) => JsonSerializer.Deserialize<SamplePostsFile>(json, Json) ?? new();

    /// <summary>Width shown in the app: Commons thumbnails are at most 1024 px wide (smaller files are served as they are).</summary>
    public const int ImageWidth = 1024;

    public static string ImageUrl(Photo p) => WikiEnricher.CommonsImageUrl(p.File);

    public static (int Width, int Height) ImageSize(Photo p) =>
        p.Width <= ImageWidth ? (p.Width, p.Height) : (ImageWidth, (int)Math.Round(p.Height * (double)ImageWidth / p.Width));

    /// <summary>A post with a video placeholder (no http(s) URL yet) is not created.</summary>
    public static bool IsReady(SamplePost post) =>
        post.Video is null || Uri.TryCreate(post.Video.Url, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp);

    /// <summary>
    /// The text of a post: the content, its hashtags (read back by <see cref="HashtagParser"/> like a real post), then the
    /// credit of every Commons photo it shows ("Ảnh: trungydang · CC BY 3.0 · Wikimedia Commons"), since the photos are
    /// not the author's own.
    /// </summary>
    public static string Content(SamplePost post, IReadOnlyDictionary<string, Photo> photos)
    {
        var text = post.Content.Trim();
        if (post.Hashtags.Count > 0) text += "\n\n" + string.Join(' ', post.Hashtags.Select(h => "#" + h.TrimStart('#')));
        var credits = post.Photos.Select(k => photos[k]).Select(p => PlaceIllustrationCatalog.Credit(p.Author, p.License)).Distinct().ToList();
        if (credits.Count > 0) text += "\n\nẢnh: " + string.Join("; ", credits);
        if (post.Video is { Author: { } author, License: { } license }) text += "\n\nVideo: " + PlaceIllustrationCatalog.Credit(author, license);
        return text;
    }
}

/// <summary>
/// Seeds data/seed/sample-posts.json at startup (on/off: Seed:Samples:Enabled). Idempotent: an account is created once
/// (by e-mail), a post once (same author and content), a place photo once (same place and URL). The accounts use the demo
/// domain and password, so <see cref="DemoDataSeeder.ResetAsync"/> also removes them and their posts.
/// </summary>
public sealed class SampleDataSeeder(AppDbContext db, IConfiguration config, IHostEnvironment env, TimeProvider clock, ILogger<SampleDataSeeder> logger)
{
    public sealed record Result(int Users, int Posts, int PlacePhotos, int Skipped, int Likes = 0, int Comments = 0, int Avatars = 0, int PostPhotos = 0);

    public static bool Enabled(IConfiguration config) => config.GetValue("Seed:Samples:Enabled", true);

    public async Task<Result?> SeedAsync(CancellationToken ct)
    {
        var dir = DataPaths.FindSeedDirectory(config, env);
        var path = dir is null ? null : Path.Combine(dir, SamplePostsFile.FileName);
        if (path is null || !File.Exists(path)) return null;
        var file = SamplePostsFile.Parse(await File.ReadAllTextAsync(path, ct));
        var photos = file.Photos.ToDictionary(p => p.Key);
        var now = clock.GetUtcNow().UtcDateTime;
        var skipped = 0;

        async Task<Guid?> PlaceIdAsync(string searchName, int? provinceId)
        {
            var id = await db.Places.AsNoTracking()
                .Where(p => p.SearchName == searchName && p.Status == PlaceStatus.Approved && !p.IsDeleted
                            && (provinceId == null || p.ProvinceId == provinceId))
                .OrderByDescending(p => p.Images.Count).Select(p => (Guid?)p.Id).FirstOrDefaultAsync(ct);
            if (id is null) logger.LogWarning("Sample data: no approved place \"{Place}\" (province {Province})", searchName, provinceId);
            return id;
        }

        // ---- official place photos (appended after the existing ones)
        var placePhotos = 0;
        foreach (var pp in file.PlacePhotos)
        {
            if (await PlaceIdAsync(pp.Place, pp.ProvinceId) is not { } placeId) { skipped++; continue; }
            var photo = photos[pp.Photo];
            var url = SamplePostsFile.ImageUrl(photo);
            if (await db.PlaceImages.AnyAsync(i => i.PlaceId == placeId && i.Url == url, ct)) continue;
            var order = await db.PlaceImages.Where(i => i.PlaceId == placeId).Select(i => (int?)i.DisplayOrder).MaxAsync(ct) ?? -1;
            db.PlaceImages.Add(new PlaceImage
            {
                PlaceId = placeId, Url = url, DisplayOrder = order + 1,
                Attribution = PlaceIllustrationCatalog.Credit(photo.Author, photo.License), SourceUrl = WikiEnricher.CommonsPageUrl(photo.File),
            });
            placePhotos++;
        }
        await db.SaveChangesAsync(ct);

        // ---- accounts
        var password = DemoDataSeeder.Options(config).Password;
        if (string.IsNullOrWhiteSpace(password))
        {
            password = Convert.ToBase64String(Guid.NewGuid().ToByteArray());
            logger.LogWarning("Seed:Demo:Password is not set: the sample accounts get a random password and cannot be used to sign in");
        }
        var hasher = new PasswordHasher<User>();
        var userRoleId = await db.Roles.Where(r => r.Name == Roles.User).Select(r => r.Id).FirstAsync(ct);
        var tagIds = await db.Tags.ToDictionaryAsync(t => t.Code, t => t.Id, ct);
        var userIds = new Dictionary<string, Guid>();
        var users = 0;
        foreach (var (u, i) in file.Users.Select((u, i) => (u, i)))
        {
            var email = $"{u.UserName}@{DemoDataSeeder.EmailDomain}";
            var normalized = email.ToUpperInvariant();
            var existing = await db.Users.Where(x => x.NormalizedEmail == normalized).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
            if (existing is { } id) { userIds[u.UserName] = id; continue; }
            var user = new User
            {
                UserName = email, NormalizedUserName = normalized, Email = email, NormalizedEmail = normalized, EmailConfirmed = true,
                ConcurrencyStamp = Guid.NewGuid().ToString(), LockoutEnabled = true, FullName = u.FullName, Bio = u.Bio,
                CreatedAt = now.AddDays(-90 + i), AvatarUrl = SeedAvatars.UrlOf(u.Avatar),
            };
            user.PasswordHash = hasher.HashPassword(user, password);
            db.Users.Add(user);
            db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = user.Id, RoleId = userRoleId });
            foreach (var code in u.Interests.Distinct())
                if (tagIds.TryGetValue(code, out var tagId)) db.UserInterests.Add(new UserInterest { UserId = user.Id, TagId = tagId });
                else logger.LogWarning("Sample data: unknown interest tag {Tag} for {User}", code, u.UserName);
            userIds[u.UserName] = user.Id;
            users++;
        }
        await db.SaveChangesAsync(ct);

        // ---- posts: newest first in the feed, a few hours apart
        var posts = 0;
        foreach (var (p, i) in file.Posts.Select((p, i) => (p, i)))
        {
            if (!SamplePostsFile.IsReady(p))
            {
                logger.LogInformation("Sample data: post of {Author} waits for a real video URL", p.Author);
                skipped++;
                continue;
            }
            if (!userIds.TryGetValue(p.Author, out var authorId)) { skipped++; continue; }
            var content = SamplePostsFile.Content(p, photos);
            if (await db.Posts.AnyAsync(x => x.AuthorId == authorId && x.Content == content, ct)) continue;
            var placeIds = new List<Guid>();
            foreach (var r in p.Places)
                if (await PlaceIdAsync(r.Place, r.ProvinceId) is { } id && !placeIds.Contains(id)) placeIds.Add(id);
            if (placeIds.Count == 0) { skipped++; continue; } // a post needs ≥ 1 approved place

            var created = now.AddHours(-(3 * i + 1));
            var post = new Post
            {
                AuthorId = authorId, Content = content, Visibility = Visibility.Public, CreatedAt = created,
                WeatherIcon = p.Weather?.Icon, WeatherTemperature = p.Weather?.Temperature, WeatherDescription = p.Weather?.Description,
                VideoUrl = p.Video?.Url, VideoDurationSeconds = p.Video?.DurationSeconds, VideoWidth = p.Video?.Width, VideoHeight = p.Video?.Height,
            };
            post.Places.AddRange(placeIds.Select((id, order) => new PostPlace { PostId = post.Id, PlaceId = id, Order = order }));
            foreach (var (key, order) in p.Photos.Take(Post.MaxImages).Select((k, o) => (k, o)))
            {
                var (w, h) = SamplePostsFile.ImageSize(photos[key]);
                post.Images.Add(new PostImage { PostId = post.Id, Url = SamplePostsFile.ImageUrl(photos[key]), Width = w, Height = h, Order = order, CreatedAt = created });
            }
            foreach (var (key, display) in HashtagParser.Parse(content))
            {
                var tag = await db.Hashtags.FirstOrDefaultAsync(x => x.Tag == key, ct)
                          ?? db.Hashtags.Local.FirstOrDefault(x => x.Tag == key);
                if (tag is null) db.Hashtags.Add(tag = new Hashtag { Tag = key, Display = display, CreatedAt = created });
                tag.PostCount++;
                post.Hashtags.Add(new PostHashtag { PostId = post.Id, HashtagId = tag.Id });
            }
            db.Posts.Add(post);
            await db.SaveChangesAsync(ct);
            posts++;
        }

        var (likes, comments) = await SeedInteractionsAsync(file, photos, userIds, now, ct);
        var avatars = await FillAvatarsAsync(file, ct);
        var postPhotos = await FillRecentPostPhotosAsync(now, ct);

        var result = new Result(users, posts, placePhotos, skipped, likes, comments, avatars, postPhotos);
        if (users + posts + placePhotos + likes + comments + avatars + postPhotos > 0) logger.LogInformation("Sample data added: {Result}", result);
        return result;
    }

    /// <summary>
    /// Likes and question-and-answer comments on every sample post, so the feed does not show only zeros. Idempotent: a
    /// comment is added once (same post, author and text), likes are topped up to the target, counters are recounted.
    /// </summary>
    private async Task<(int Likes, int Comments)> SeedInteractionsAsync(SamplePostsFile file, Dictionary<string, SamplePostsFile.Photo> photos,
        Dictionary<string, Guid> userIds, DateTime now, CancellationToken ct)
    {
        var sampleIds = file.Users.Where(u => userIds.ContainsKey(u.UserName)).Select(u => userIds[u.UserName]).ToList();
        var demoIds = await db.Users.AsNoTracking()
            .Where(u => u.Email != null && u.Email.StartsWith("demo") && u.Email.EndsWith("@" + DemoDataSeeder.EmailDomain) && u.DeletedAt == null)
            .OrderBy(u => u.Email).Select(u => u.Id).Take(SamplePostsFile.MaxLikes).ToListAsync(ct);
        Reaction[] reactions = [Reaction.Like, Reaction.Love, Reaction.Like, Reaction.Surprised, Reaction.Like, Reaction.Love, Reaction.Curious];
        int likes = 0, comments = 0;
        foreach (var p in file.Posts)
        {
            if (!SamplePostsFile.IsReady(p) || !userIds.TryGetValue(p.Author, out var authorId)) continue;
            var content = SamplePostsFile.Content(p, photos);
            var post = await db.Posts.FirstOrDefaultAsync(x => x.AuthorId == authorId && x.Content == content, ct);
            if (post is null) continue;

            // ---- likes: other sample accounts first, then demo accounts, never the author
            var target = Math.Clamp(p.Likes, 0, SamplePostsFile.MaxLikes);
            var liked = await db.Likes.Where(l => l.PostId == post.Id).Select(l => l.UserId).ToListAsync(ct);
            var pool = sampleIds.Concat(demoIds).Where(id => id != authorId).Distinct().ToList();
            var k = 0;
            foreach (var id in pool.Where(id => !liked.Contains(id)).Take(Math.Max(0, target - liked.Count)))
            {
                db.Likes.Add(new Like
                {
                    UserId = id, PostId = post.Id, Reaction = reactions[k % reactions.Length],
                    CreatedAt = Min(post.CreatedAt.AddMinutes(11 + 23 * k), now),
                });
                k++;
                likes++;
            }

            // ---- comments: question, then the author's reply under it
            foreach (var (c, i) in (p.Comments ?? []).Select((c, i) => (c, i)))
            {
                if (!userIds.TryGetValue(c.Author, out var askerId) || askerId == authorId) continue;
                var asked = Min(post.CreatedAt.AddMinutes(40 + 95 * i), now);
                var question = await db.Comments.FirstOrDefaultAsync(x => x.PostId == post.Id && x.AuthorId == askerId && x.Content == c.Text, ct);
                if (question is null)
                {
                    db.Comments.Add(question = new Comment { PostId = post.Id, AuthorId = askerId, Content = c.Text, CreatedAt = asked });
                    comments++;
                }
                if (string.IsNullOrWhiteSpace(c.Reply)
                    || await db.Comments.AnyAsync(x => x.PostId == post.Id && x.ParentId == question.Id && x.AuthorId == authorId, ct)) continue;
                db.Comments.Add(new Comment
                {
                    PostId = post.Id, AuthorId = authorId, ParentId = question.Id, Content = c.Reply.Trim(),
                    CreatedAt = Min(asked.AddMinutes(17 + 6 * i), now),
                });
                comments++;
            }
            await db.SaveChangesAsync(ct);
            post.LikeCount = await db.Likes.CountAsync(l => l.PostId == post.Id, ct);
            post.CommentCount = await db.Comments.CountAsync(x => x.PostId == post.Id && !x.IsDeleted && !x.IsHidden, ct);
            await db.SaveChangesAsync(ct);
        }
        return (likes, comments);
    }

    /// <summary>Demo and sample accounts without an avatar get one (sample: its own key; demo: round-robin by number).</summary>
    private async Task<int> FillAvatarsAsync(SamplePostsFile file, CancellationToken ct)
    {
        var keys = file.Users.Where(u => u.Avatar is not null)
            .ToDictionary(u => $"{u.UserName}@{DemoDataSeeder.EmailDomain}".ToUpperInvariant(), u => u.Avatar);
        var missing = await db.Users
            .Where(u => u.AvatarUrl == null && u.DeletedAt == null && u.Email != null && u.Email.EndsWith("@" + DemoDataSeeder.EmailDomain))
            .ToListAsync(ct);
        foreach (var u in missing)
            u.AvatarUrl = keys.TryGetValue(u.NormalizedEmail ?? "", out var key) ? SeedAvatars.UrlOf(key) : SeedAvatars.ForEmail(u.Email!);
        if (missing.Count > 0) await db.SaveChangesAsync(ct);
        return missing.Count;
    }

    /// <summary>
    /// Explore shows the newest public posts first: a recent demo post (14 days) without a photo gets the official photo of
    /// its first place, when the place has one, so the first screen of Explore is not a wall of text.
    /// </summary>
    private async Task<int> FillRecentPostPhotosAsync(DateTime now, CancellationToken ct)
    {
        var since = now.AddDays(-RecentPhotoDays);
        var candidates = await db.Posts
            .Where(p => p.CreatedAt >= since && p.Visibility == Visibility.Public && !p.IsDeleted && !p.IsHidden && p.VideoUrl == null
                        && !p.Images.Any()
                        && db.Users.Any(u => u.Id == p.AuthorId && u.Email != null && u.Email.EndsWith("@" + DemoDataSeeder.EmailDomain)))
            .Select(p => new
            {
                p.Id, p.CreatedAt,
                Photo = db.PlaceImages.Where(i => i.PlaceId == p.Places.OrderBy(x => x.Order).Select(x => x.PlaceId).FirstOrDefault())
                    .OrderBy(i => i.DisplayOrder).Select(i => i.Url).FirstOrDefault(),
            })
            .Where(x => x.Photo != null).ToListAsync(ct);
        foreach (var c in candidates)
            db.PostImages.Add(new PostImage { PostId = c.Id, Url = c.Photo!, Width = 1200, Height = 800, Order = 0, CreatedAt = c.CreatedAt });
        if (candidates.Count > 0) await db.SaveChangesAsync(ct);
        return candidates.Count;
    }

    /// <summary>Recent demo posts (this many days) are shown with a photo when their place has one.</summary>
    public const int RecentPhotoDays = 14;

    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;
}
