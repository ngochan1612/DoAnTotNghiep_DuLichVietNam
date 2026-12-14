using Bogus;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using TourV.Application.Common;
using TourV.Domain.Common;
using TourV.Domain.Journal;
using TourV.Domain.Places;
using TourV.Domain.Prices;
using TourV.Domain.Social;
using TourV.Domain.Users;
using TourV.Infrastructure.Persistence;

namespace TourV.Infrastructure.Seed;

public sealed class DemoSeedOptions
{
    public const string Section = "Seed:Demo";
    /// <summary>On/off flag: generate the demo data at API startup when it does not exist yet.</summary>
    public bool Enabled { get; set; }
    public int Users { get; set; } = 150;
    /// <summary>Fixed seed: the same data every time (reproducible measurements).</summary>
    public int RandomSeed { get; set; } = 2026;
    /// <summary>Password of every demo account (user-secrets). Without it the demo accounts cannot sign in.</summary>
    public string? Password { get; set; }
    /// <summary>At API startup, top up the admin demo data (QT01 charts of the last 6 months, pending queues) when demo accounts exist.</summary>
    public bool TopUpAdmin { get; set; } = true;
}

public sealed record DemoSeedResult(int Users, int Follows, int CheckIns, int Reviews, int Posts, int Likes, int Comments, int PriceReports,
    int Reports);

/// <summary>
/// Demo data generated with Bogus: users, follows, check-ins, reviews, posts, likes, comments,
/// price reports and a few violation reports. The data follows the business rules (check-in ≤ 300 m and once a day,
/// ≥ 1 approved place per post, one review per user and place) and is not uniform on purpose: users prefer places
/// that match their interests, near home, popular places and places their followees visited, with weekend and
/// seasonal peaks. Demo accounts use the domain <see cref="EmailDomain"/>.
/// </summary>
public sealed partial class DemoDataSeeder(AppDbContext db, IConfiguration config, TimeProvider clock, ILogger<DemoDataSeeder> logger)
{
    public const string EmailDomain = "demo.tourv.local";
    private const int HcmProvinceId = 79;
    private const double EarthMetersPerDegree = 111_320;

    private sealed record PlaceInfo(Guid Id, string Name, int CategoryId, string CategoryCode, int? ProvinceId, double Lat, double Lng,
        List<int> TagIds, string? ImageUrl, bool HasDescription);

    private sealed class DemoUser
    {
        public required User Entity { get; init; }
        public required double HomeLat { get; init; }
        public required double HomeLng { get; init; }
        public required List<int> Interests { get; init; }
        public required HashSet<int> Categories { get; init; }
        public required int Activity { get; init; }
        public required bool Traveler { get; init; }
        public required double Influence { get; init; }
        public HashSet<Guid> Followees { get; } = [];
        public HashSet<Guid> Followers { get; } = [];
        public HashSet<Guid> Visited { get; } = [];
    }

    public static DemoSeedOptions Options(IConfiguration config) => config.GetSection(DemoSeedOptions.Section).Get<DemoSeedOptions>() ?? new();

    public Task<bool> ExistsAsync(CancellationToken ct) => db.Users.AnyAsync(u => u.Email != null && u.Email.EndsWith("@" + EmailDomain), ct);

    /// <summary>Removes every demo account and what it created (one transaction), then recomputes the counters.</summary>
    public async Task<int> ResetAsync(CancellationToken ct)
    {
        db.Database.SetCommandTimeout(TimeSpan.FromMinutes(5));
        var removed = await db.Users.CountAsync(u => u.Email != null && u.Email.EndsWith("@" + EmailDomain), ct);
        await db.Database.ExecuteSqlRawAsync($"""
            SET XACT_ABORT ON;
            BEGIN TRAN;
            DECLARE @u TABLE (Id uniqueidentifier PRIMARY KEY);
            INSERT INTO @u SELECT Id FROM Users WHERE Email LIKE '%@{EmailDomain}';
            DECLARE @p TABLE (Id uniqueidentifier PRIMARY KEY);
            INSERT INTO @p SELECT Id FROM Posts WHERE AuthorId IN (SELECT Id FROM @u);
            DELETE FROM Notifications WHERE UserId IN (SELECT Id FROM @u) OR ActorId IN (SELECT Id FROM @u) OR PostId IN (SELECT Id FROM @p);
            DELETE FROM Reports WHERE ReporterId IN (SELECT Id FROM @u) OR TargetId IN (SELECT Id FROM @p) OR TargetId IN (SELECT Id FROM @u);
            DELETE FROM Likes WHERE UserId IN (SELECT Id FROM @u) OR PostId IN (SELECT Id FROM @p);
            DELETE FROM SavedPosts WHERE UserId IN (SELECT Id FROM @u) OR PostId IN (SELECT Id FROM @p);
            DELETE FROM Shares WHERE UserId IN (SELECT Id FROM @u) OR PostId IN (SELECT Id FROM @p);
            DELETE FROM Comments WHERE ParentId IS NOT NULL AND (PostId IN (SELECT Id FROM @p) OR AuthorId IN (SELECT Id FROM @u));
            DELETE FROM Comments WHERE PostId IN (SELECT Id FROM @p) OR AuthorId IN (SELECT Id FROM @u);
            DELETE FROM PostHashtags WHERE PostId IN (SELECT Id FROM @p);
            DELETE FROM PostImages WHERE PostId IN (SELECT Id FROM @p);
            DELETE FROM PostPlaces WHERE PostId IN (SELECT Id FROM @p);
            DELETE FROM Posts WHERE Id IN (SELECT Id FROM @p);
            DELETE FROM Follows WHERE FollowerId IN (SELECT Id FROM @u) OR FolloweeId IN (SELECT Id FROM @u);
            DELETE FROM CheckIns WHERE UserId IN (SELECT Id FROM @u);
            DELETE FROM Reviews WHERE UserId IN (SELECT Id FROM @u);
            DELETE FROM PriceReports WHERE UserId IN (SELECT Id FROM @u);
            DELETE FROM AiRequestLogs WHERE UserId IN (SELECT Id FROM @u);
            DELETE FROM CollectionPlaces WHERE CollectionId IN (SELECT Id FROM Collections WHERE OwnerId IN (SELECT Id FROM @u));
            DELETE FROM Collections WHERE OwnerId IN (SELECT Id FROM @u);
            DELETE FROM UserPrivacySettings WHERE UserId IN (SELECT Id FROM @u);
            DELETE FROM UserInterests WHERE UserId IN (SELECT Id FROM @u);
            DELETE FROM RefreshTokens WHERE UserId IN (SELECT Id FROM @u);
            DELETE FROM DeviceTokens WHERE UserId IN (SELECT Id FROM @u);
            DELETE FROM GroupMemberInvites WHERE InviteeId IN (SELECT Id FROM @u) OR InviterId IN (SELECT Id FROM @u);
            DELETE FROM UserRoles WHERE UserId IN (SELECT Id FROM @u);
            DELETE FROM Users WHERE Id IN (SELECT Id FROM @u);
            UPDATE Places SET RatingCount = 0, RatingAverage = 0 WHERE RatingCount <> 0 AND Id NOT IN (SELECT PlaceId FROM Reviews);
            UPDATE p SET p.RatingCount = s.Cnt, p.RatingAverage = s.Average
            FROM Places p JOIN (SELECT PlaceId, COUNT(*) AS Cnt, AVG(CAST(Rating AS float)) AS Average FROM Reviews GROUP BY PlaceId) s ON s.PlaceId = p.Id;
            UPDATE h SET h.PostCount = (SELECT COUNT(*) FROM PostHashtags ph JOIN Posts x ON x.Id = ph.PostId WHERE ph.HashtagId = h.Id AND x.IsDeleted = 0)
            FROM Hashtags h;
            COMMIT;
            """, ct);
        logger.LogInformation("Demo data removed: {Count} accounts", removed);
        return removed;
    }

    public async Task<DemoSeedResult?> SeedAsync(int? userCount, CancellationToken ct)
    {
        if (await ExistsAsync(ct))
        {
            logger.LogInformation("Demo data already present ({Domain}): nothing generated", EmailDomain);
            return null;
        }
        var options = Options(config);
        var f = new Faker("vi") { Random = new Randomizer(options.RandomSeed) };
        var r = f.Random;
        var now = clock.GetUtcNow().UtcDateTime;
        var today = VietnamTime.Today(clock);

        var places = await db.Places.AsNoTracking()
            .Where(p => p.Status == PlaceStatus.Approved && !p.Category.IsEmergency)
            .OrderBy(p => p.Id)
            .Select(p => new PlaceInfo(p.Id, p.Name, p.CategoryId, p.Category.Code, p.ProvinceId, p.Location.Y, p.Location.X,
                p.Tags.Select(t => t.TagId).ToList(), p.Images.OrderBy(i => i.DisplayOrder).Select(i => i.Url).FirstOrDefault(), p.Description != null))
            .ToListAsync(ct);
        var hcm = places.Where(p => p.ProvinceId == HcmProvinceId).ToList();
        var elsewhere = places.Where(p => p.ProvinceId is not null && p.ProvinceId != HcmProvinceId).GroupBy(p => p.ProvinceId!.Value)
            .Where(g => g.Count() >= 3).ToDictionary(g => g.Key, g => g.ToList());
        if (hcm.Count < 50)
        {
            logger.LogError("Demo data needs the OSM places of TP.HCM (import-osm hcm-detail first)");
            return null;
        }
        var tagIds = await db.Tags.Select(t => t.Id).OrderBy(id => id).ToListAsync(ct);
        var userRoleId = await db.Roles.Where(x => x.Name == Roles.User).Select(x => x.Id).FirstAsync(ct);

        // Latent popularity and quality of each place (popular places get enough check-ins for "thời điểm lý tưởng").
        var popularity = places.ToDictionary(p => p.Id, p =>
            Math.Exp(Normal(r, 0, 1.6)) * (p.ImageUrl is null ? 1 : 8) * (p.HasDescription ? 3 : 1));
        var quality = places.ToDictionary(p => p.Id, _ => Math.Clamp(Normal(r, 3.9, 0.5), 2.5, 4.8));

        // ---- users, interests, follows
        var count = Math.Clamp(userCount ?? options.Users, 10, 5000);
        var password = options.Password;
        if (string.IsNullOrWhiteSpace(password))
        {
            password = Convert.ToBase64String(r.Bytes(18));
            logger.LogWarning("Seed:Demo:Password is not set: demo accounts get a random password and cannot be used to sign in");
        }
        var passwordHash = new PasswordHasher<User>().HashPassword(new User(), password);
        var users = new List<DemoUser>(count);
        for (var i = 1; i <= count; i++)
        {
            var email = $"demo{i:000}@{EmailDomain}";
            var interests = r.Shuffle(tagIds).Take(r.Int(3, 6)).ToList();
            var categories = interests.Select(CategoryOfTag).Where(c => c > 0).ToHashSet();
            categories.Add(r.ArrayElement(new[] { 1, 2, 3, 5, 6 }));
            var nearCenter = r.Bool(0.75f);
            users.Add(new DemoUser
            {
                Entity = new User
                {
                    UserName = email, NormalizedUserName = email.ToUpperInvariant(), Email = email, NormalizedEmail = email.ToUpperInvariant(),
                    EmailConfirmed = true, PasswordHash = passwordHash, SecurityStamp = Guid.NewGuid().ToString("N").ToUpperInvariant(),
                    ConcurrencyStamp = Guid.NewGuid().ToString(), LockoutEnabled = true,
                    FullName = f.Name.FullName(), Bio = r.Bool(0.5f) ? r.ArrayElement(Bios) : null, AvatarUrl = SeedAvatars.ForIndex(i - 1),
                    CreatedAt = now.AddDays(-r.Int(200, 420)).AddMinutes(r.Int(0, 1439)),
                },
                // Home: mostly the central districts, some in the suburbs.
                HomeLat = 10.7769 + Normal(r, 0, nearCenter ? 0.03 : 0.08),
                HomeLng = 106.7009 + Normal(r, 0, nearCenter ? 0.03 : 0.08),
                Interests = interests,
                Categories = categories,
                Activity = (int)Math.Clamp(Math.Round(Math.Exp(Normal(r, 2.6, 0.7))), 3, 90),
                Traveler = r.Bool(0.3f),
                Influence = Math.Pow(1 - r.Double(0, 0.999), -0.8), // Pareto: a few users get many followers
            });
        }
        var byId = users.ToDictionary(u => u.Entity.Id);
        var follows = new List<Follow>();
        foreach (var u in users)
        {
            var target = r.Int(3, 20);
            var others = users.Where(o => o != u).ToList();
            var weights = others.Select(o => o.Influence).ToArray();
            for (var k = 0; k < target * 3 && u.Followees.Count < target; k++)
            {
                var other = others[PickIndex(r, weights)];
                if (!u.Followees.Add(other.Entity.Id)) continue;
                other.Followers.Add(u.Entity.Id);
                follows.Add(new Follow { FollowerId = u.Entity.Id, FolloweeId = other.Entity.Id, CreatedAt = u.Entity.CreatedAt.AddDays(r.Int(1, 60)) });
            }
        }

        // ---- check-ins: interests × popularity × distance from home, plus places visited by followees
        var checkIns = new List<CheckIn>();
        var taken = new HashSet<(Guid, Guid, DateOnly)>();
        var placeById = places.ToDictionary(p => p.Id);
        foreach (var u in r.Shuffle(users).ToList())
        {
            var weights = hcm.Select(p => popularity[p.Id] * Affinity(u, p) * Math.Exp(-DistanceKm(u.HomeLat, u.HomeLng, p.Lat, p.Lng) / 7)).ToArray();
            var social = u.Followees.SelectMany(id => byId[id].Visited).Distinct().Where(id => placeById[id].ProvinceId == HcmProvinceId).ToList();
            for (var k = 0; k < u.Activity; k++)
            {
                var place = social.Count > 0 && r.Bool(0.2f) ? placeById[r.ListItem(social)] : hcm[PickIndex(r, weights)];
                AddCheckIn(u, place, AtHour(r, RandomDay(r, today, 365), place.CategoryCode));
            }
            if (u.Traveler && elsewhere.Count > 0)
            {
                var provinces = elsewhere.Keys.ToList();
                for (var trip = r.Int(1, 3); trip > 0; trip--)
                {
                    var spots = elsewhere[r.ListItem(provinces)];
                    var start = r.Int(3, 360);
                    var days = r.Int(2, 4);
                    for (var d = 0; d < days && start - d >= 1; d++)
                        foreach (var place in r.Shuffle(spots).Take(r.Int(1, 3)))
                            AddCheckIn(u, place, AtHour(r, today.AddDays(-(start - d)), place.CategoryCode));
                }
            }
        }

        void AddCheckIn(DemoUser u, PlaceInfo place, DateTime local)
        {
            var date = DateOnly.FromDateTime(local);
            if (!taken.Add((u.Entity.Id, place.Id, date))) return; // once per place per day (Vietnam time)
            var utc = DateTime.SpecifyKind(local - VietnamTime.Offset, DateTimeKind.Utc);
            if (utc > now || utc < u.Entity.CreatedAt) return;
            var (lat, lng) = Nearby(r, place.Lat, place.Lng, r.Double(10, 250));
            checkIns.Add(new CheckIn
            {
                UserId = u.Entity.Id, PlaceId = place.Id, CheckedInAt = utc, LocalDate = date, Location = Geo.Point(lat, lng),
                DistanceMeters = Math.Round(Geo.HaversineMeters(place.Lat, place.Lng, lat, lng), 1),
                Visibility = r.WeightedRandom(new[] { Visibility.Followers, Visibility.Public, Visibility.Private }, new[] { 0.6f, 0.3f, 0.1f }),
                Note = r.Bool(0.2f) ? r.ArrayElement(CheckInNotes) : null, CreatedAt = utc,
            });
            u.Visited.Add(place.Id);
        }

        // ---- reviews: one per user and place, rating around the latent quality
        var reviews = new List<Review>();
        foreach (var g in checkIns.GroupBy(c => (c.UserId, c.PlaceId)))
        {
            if (!r.Bool(0.35f)) continue;
            var rating = (int)Math.Clamp(Math.Round(quality[g.Key.PlaceId] + Normal(r, 0, 0.8)), 1, 5);
            reviews.Add(new Review
            {
                UserId = g.Key.UserId, PlaceId = g.Key.PlaceId, Rating = rating,
                Content = r.Bool(0.8f) ? r.ArrayElement(ReviewTexts[rating - 1]) : null,
                CreatedAt = Min(g.Min(c => c.CheckedInAt).AddHours(r.Double(1, 30)), now),
            });
        }

        // ---- posts (≥ 1 place), hashtags, likes, comments
        var hashtags = new Dictionary<string, Hashtag>();
        var posts = new List<Post>();
        foreach (var c in checkIns.Where(_ => r.Bool(0.22f)))
        {
            var place = placeById[c.PlaceId];
            var tags = HashtagsFor(place);
            var content = string.Format(r.ArrayElement(PostTemplates), place.Name, r.ArrayElement(PostAdjectives), r.ArrayElement(PostTips))
                          + " " + string.Join(' ', r.Shuffle(tags).Take(r.Int(1, 2)));
            var created = c.CheckedInAt.AddMinutes(r.Int(5, 120));
            if (created > now) created = now;
            var post = new Post
            {
                AuthorId = c.UserId, Content = content, CreatedAt = created,
                Visibility = r.WeightedRandom(new[] { Visibility.Public, Visibility.Followers, Visibility.Private }, new[] { 0.75f, 0.2f, 0.05f }),
            };
            post.Places.Add(new PostPlace { PostId = post.Id, PlaceId = place.Id, Order = 0 });
            if (place.ImageUrl is not null && (r.Bool(0.6f) | created >= now.AddDays(-SampleDataSeeder.RecentPhotoDays)))
                post.Images.Add(new PostImage { PostId = post.Id, Url = place.ImageUrl, Width = 1200, Height = 800, Order = 0, CreatedAt = created });
            foreach (var (key, display) in HashtagParser.Parse(content))
            {
                if (!hashtags.TryGetValue(key, out var h)) hashtags[key] = h = new Hashtag { Tag = key, Display = display, CreatedAt = created };
                h.PostCount++;
                post.Hashtags.Add(new PostHashtag { PostId = post.Id, HashtagId = h.Id });
            }
            posts.Add(post);
        }
        var likes = new List<Like>();
        var comments = new List<Comment>();
        // XH03: mostly likes, some of the other five reactions. Own randomizer so the rest of the demo data stays the same.
        var moods = new Randomizer(options.RandomSeed + 7);
        Reaction[] reactions = [Reaction.Like, Reaction.Love, Reaction.Curious, Reaction.Surprised, Reaction.Angry, Reaction.Sad];
        float[] reactionWeights = [0.50f, 0.25f, 0.08f, 0.10f, 0.02f, 0.05f];
        foreach (var post in posts.Where(p => p.Visibility != Visibility.Private))
        {
            var author = byId[post.AuthorId];
            var likers = author.Followers.Where(_ => r.Bool(0.3f)).ToHashSet();
            if (post.Visibility == Visibility.Public)
                foreach (var _ in Enumerable.Range(0, r.Int(0, 3))) likers.Add(r.ListItem(users).Entity.Id);
            likers.Remove(post.AuthorId);
            foreach (var id in likers)
                likes.Add(new Like
                {
                    UserId = id, PostId = post.Id, Reaction = moods.WeightedRandom(reactions, reactionWeights),
                    CreatedAt = Min(post.CreatedAt.AddMinutes(r.Int(1, 4000)), now),
                });
            post.LikeCount = likers.Count;
            if (!r.Bool(0.25f) || author.Followers.Count == 0) continue;
            foreach (var _ in Enumerable.Range(0, r.Int(1, 3)))
                comments.Add(new Comment
                {
                    PostId = post.Id, AuthorId = r.ListItem(author.Followers.ToList()), Content = r.ArrayElement(CommentTexts),
                    CreatedAt = Min(post.CreatedAt.AddMinutes(r.Int(2, 3000)), now),
                });
            post.CommentCount = comments.Count(cm => cm.PostId == post.Id);
        }

        // ---- price reports (PR): the most visited places, GPS proof within 300 m, a few outliers in the moderation queue
        var priceReports = new List<PriceReport>();
        var visitsByPlace = checkIns.GroupBy(c => c.PlaceId).ToDictionary(g => g.Key, g => g.Select(c => c.UserId).Distinct().ToList());
        var pricePlaces = visitsByPlace.OrderByDescending(kv => kv.Value.Count).Take(60).Select(kv => kv.Key)
            .Concat(r.Shuffle(visitsByPlace.Keys.ToList()).Take(20)).Distinct().Select(id => placeById[id]).ToList();
        foreach (var place in pricePlaces)
            foreach (var (type, name, low, high) in PriceItemsFor(place.CategoryCode))
            {
                var basePrice = r.Int(low, high);
                var reporters = visitsByPlace[place.Id];
                for (var n = r.Int(3, 20); n > 0; n--)
                {
                    var outlier = r.Bool(0.04f);
                    var price = (long)Math.Max(1000, Math.Round(basePrice * Math.Exp(Normal(r, 0, 0.15)) * (outlier ? r.Double(3.3, 4.5) : 1) / 1000) * 1000);
                    var paid = today.AddDays(-r.Int(1, 175));
                    var (lat, lng) = Nearby(r, place.Lat, place.Lng, r.Double(20, 220));
                    priceReports.Add(new PriceReport
                    {
                        PlaceId = place.Id, UserId = r.Bool(0.8f) ? r.ListItem(reporters) : r.ListItem(users).Entity.Id,
                        ItemType = type, ItemName = name, Price = price, PaidAt = paid, Location = Geo.Point(lat, lng),
                        DistanceMeters = Math.Round(Geo.HaversineMeters(place.Lat, place.Lng, lat, lng), 1),
                        Status = outlier ? PriceReportStatus.Pending : PriceReportStatus.Approved,
                        FlagReason = outlier ? Messages.PriceFlagReason(PriceRules.ModerationFactor) : null,
                        CreatedAt = paid.ToDateTime(new TimeOnly(r.Int(1, 13), r.Int(0, 59)), DateTimeKind.Utc),
                    });
                }
            }

        // ---- a few pending violation reports for the moderation queue (QT03)
        var violationReports = new List<Report>();
        var publicPosts = posts.Where(p => p.Visibility == Visibility.Public).ToList();
        foreach (var post in r.Shuffle(publicPosts).Take(5))
            violationReports.Add(NewReport(ReportTargetType.Post, post.Id, post.AuthorId));
        foreach (var comment in r.Shuffle(comments).Take(2))
            violationReports.Add(NewReport(ReportTargetType.Comment, comment.Id, comment.AuthorId));
        foreach (var review in r.Shuffle(reviews.Where(x => x.Content != null).ToList()).Take(1))
            violationReports.Add(NewReport(ReportTargetType.Review, review.Id, review.UserId));

        Report NewReport(ReportTargetType type, Guid targetId, Guid authorId)
        {
            Guid reporter;
            do reporter = r.ListItem(users).Entity.Id; while (reporter == authorId);
            return new Report
            {
                ReporterId = reporter, TargetType = type, TargetId = targetId,
                Reason = r.ArrayElement(new[] { ReportReason.Spam, ReportReason.Inappropriate, ReportReason.FalseInformation }),
                Details = r.ArrayElement(ReportDetails), Status = ReportStatus.Pending, CreatedAt = now.AddHours(-r.Int(1, 72)),
            };
        }

        // ---- save in batches (thousands of rows)
        db.ChangeTracker.AutoDetectChangesEnabled = false;
        try
        {
            await SaveAsync(users.Select(u => u.Entity), ct);
            await SaveAsync(users.Select(u => new IdentityUserRole<Guid> { UserId = u.Entity.Id, RoleId = userRoleId }), ct);
            await SaveAsync(users.SelectMany(u => u.Interests.Select(t => new UserInterest { UserId = u.Entity.Id, TagId = t })), ct);
            await SaveAsync(follows, ct);
            await SaveAsync(checkIns, ct);
            await SaveAsync(reviews, ct);
            // Hashtags already used by real posts are reused (their counter grows), the others are created.
            var keys = hashtags.Keys.ToList();
            var existing = await db.Hashtags.AsNoTracking().Where(h => keys.Contains(h.Tag)).ToDictionaryAsync(h => h.Tag, ct);
            var keyOfId = hashtags.ToDictionary(kv => kv.Value.Id, kv => kv.Key);
            foreach (var ph in posts.SelectMany(p => p.Hashtags))
                if (existing.TryGetValue(keyOfId[ph.HashtagId], out var old)) ph.HashtagId = old.Id;
            await SaveAsync(hashtags.Where(kv => !existing.ContainsKey(kv.Key)).Select(kv => kv.Value), ct);
            await SaveAsync(posts, ct);
            foreach (var (key, old) in existing)
            {
                var added = hashtags[key].PostCount;
                await db.Hashtags.Where(h => h.Id == old.Id).ExecuteUpdateAsync(s => s.SetProperty(h => h.PostCount, h => h.PostCount + added), ct);
            }
            await SaveAsync(likes, ct);
            await SaveAsync(comments, ct);
            await SaveAsync(priceReports, ct);
            await SaveAsync(violationReports, ct);
        }
        finally
        {
            db.ChangeTracker.AutoDetectChangesEnabled = true;
        }

        // Denormalised rating of places, recomputed from the reviews table (same rule as ReviewService).
        await db.Database.ExecuteSqlRawAsync("""
            UPDATE p SET p.RatingCount = s.Cnt, p.RatingAverage = s.Average
            FROM Places p JOIN (SELECT PlaceId, COUNT(*) AS Cnt, AVG(CAST(Rating AS float)) AS Average FROM Reviews GROUP BY PlaceId) s ON s.PlaceId = p.Id
            """, ct);

        var result = new DemoSeedResult(users.Count, follows.Count, checkIns.Count, reviews.Count, posts.Count, likes.Count, comments.Count,
            priceReports.Count, violationReports.Count);
        logger.LogInformation("Demo data generated: {Result}", result);
        return result;
    }

    private async Task SaveAsync<T>(IEnumerable<T> rows, CancellationToken ct) where T : class
    {
        foreach (var chunk in rows.Chunk(1500))
        {
            db.Set<T>().AddRange(chunk);
            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }
    }

    // ---------------------------------------------------------------- behaviour model

    private static double Affinity(DemoUser u, PlaceInfo p) =>
        u.Categories.Contains(p.CategoryId) || p.TagIds.Any(u.Interests.Contains) ? 3.5 : 1;

    private static int CategoryOfTag(int tagId) => tagId switch
    {
        10 => 3,                       // coffee -> Cà phê
        11 => 2,                       // local food -> Ẩm thực
        6 or 7 or 8 => 6,              // religious, museum, heritage -> Văn hóa – Lịch sử
        1 or 2 or 3 or 4 or 5 or 14 => 5, // beach, mountain, waterfall, cave, national park, island -> Thiên nhiên
        12 or 13 => 4,                 // homestay, hotel -> Lưu trú
        9 or 15 => 1,                  // viewpoint, landmark -> Tham quan
        _ => 0,
    };

    private static readonly double[] MonthWeights = [0, 1.2, 1.4, 1.0, 1.1, 0.9, 1.2, 1.3, 1.1, 0.9, 0.8, 0.9, 1.3];
    private static readonly double[] DayWeights = [1.7, 0.8, 0.75, 0.8, 0.85, 1.1, 1.9]; // Sunday ... Saturday

    /// <summary>A day in the last <paramref name="maxDaysAgo"/> days: weekends and holiday months are busier.</summary>
    private static DateOnly RandomDay(Randomizer r, DateOnly today, int maxDaysAgo)
    {
        DateOnly day;
        do day = today.AddDays(-r.Int(1, Math.Max(1, maxDaysAgo)));
        while (r.Double() > MonthWeights[day.Month] * DayWeights[(int)day.DayOfWeek] / 2.7);
        return day;
    }

    /// <summary>A local time on that day; the hours depend on the category (cafés in the morning, food at meal times…).</summary>
    private static DateTime AtHour(Randomizer r, DateOnly day, string category)
    {
        var hours = category switch
        {
            "cafe" => new[] { 7, 8, 9, 10, 14, 15, 16, 19, 20 },
            "food" => new[] { 6, 7, 11, 12, 12, 13, 18, 18, 19, 20 },
            "lodging" => new[] { 13, 14, 14, 15, 20, 21 },
            "nature" => new[] { 6, 7, 8, 9, 15, 16, 17 },
            _ => new[] { 8, 9, 9, 10, 10, 15, 16, 17 },
        };
        return day.ToDateTime(new TimeOnly(r.ArrayElement(hours), r.Int(0, 59)));
    }

    private static IEnumerable<(PriceItemType Type, string Name, int Low, int High)> PriceItemsFor(string category) => category switch
    {
        "cafe" => [(PriceItemType.Drink, "Cà phê sữa đá", 25_000, 60_000), (PriceItemType.Parking, "Gửi xe máy", 3_000, 10_000)],
        "food" => [(PriceItemType.Food, "Món chính một phần", 35_000, 90_000), (PriceItemType.Drink, "Trà đá / nước ngọt", 5_000, 20_000)],
        "lodging" => [(PriceItemType.Room, "Phòng đôi một đêm", 350_000, 1_200_000)],
        _ => [(PriceItemType.Ticket, "Vé người lớn", 15_000, 150_000), (PriceItemType.Parking, "Gửi xe máy", 5_000, 20_000)],
    };

    private static string[] HashtagsFor(PlaceInfo p)
    {
        var region = p.ProvinceId == HcmProvinceId ? "#SaiGon" : "#DuLichVietNam";
        return p.CategoryCode switch
        {
            "cafe" => ["#CaPhe", region, "#Chill"],
            "food" => ["#AmThuc", "#AnNgon", region],
            "nature" => ["#ThienNhien", "#DuLich", region],
            "culture-history" => ["#LichSu", "#VanHoa", region],
            "lodging" => ["#NghiDuong", region],
            _ => ["#DuLich", "#CheckIn", region],
        };
    }

    private static double Normal(Randomizer r, double mean, double sd)
    {
        var u1 = 1.0 - r.Double();
        var u2 = r.Double();
        return mean + sd * Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Sin(2.0 * Math.PI * u2);
    }

    private static int PickIndex(Randomizer r, double[] weights)
    {
        var total = weights.Sum();
        var x = r.Double() * total;
        for (var i = 0; i < weights.Length; i++)
        {
            x -= weights[i];
            if (x <= 0) return i;
        }
        return weights.Length - 1;
    }

    private static (double Lat, double Lng) Nearby(Randomizer r, double lat, double lng, double meters)
    {
        var bearing = r.Double(0, 2 * Math.PI);
        return (lat + meters * Math.Cos(bearing) / EarthMetersPerDegree,
            lng + meters * Math.Sin(bearing) / (EarthMetersPerDegree * Math.Cos(lat * Math.PI / 180)));
    }

    private static double DistanceKm(double lat1, double lng1, double lat2, double lng2) => Geo.HaversineMeters(lat1, lng1, lat2, lng2) / 1000;

    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;

    // ---------------------------------------------------------------- Vietnamese texts (fixed templates)

    private static readonly string[] Bios =
    [
        "Mê cà phê và những con hẻm nhỏ.", "Cuối tuần là phải đi.", "Thích chụp ảnh phong cảnh.", "Ăn khắp Sài Gòn.",
        "Đi để biết, viết để nhớ.", "Yêu biển, ghét nắng.",
    ];

    private static readonly string[] CheckInNotes = ["Đông vui", "Lần đầu ghé", "Quay lại lần nữa", "Đi cùng gia đình", "Hẹn bạn ở đây"];

    private static readonly string[] PostTemplates =
    [
        "Ghé {0} hôm nay, {1}. {2}", "{0} đúng là đáng đi một lần, {1}. {2}", "Cuối tuần thong thả ở {0}, {1}.",
        "Check-in {0} cùng hội bạn, {1}. {2}", "Lần thứ hai quay lại {0}, vẫn {1}. {2}",
    ];

    private static readonly string[] PostAdjectives =
    [
        "không khí dễ chịu", "cảnh đẹp hơn mong đợi", "đồ uống ngon, giá hợp lý", "hơi đông nhưng vẫn vui", "rất đáng thử",
        "chỗ ngồi thoải mái",
    ];

    private static readonly string[] PostTips =
    [
        "Nên đi sớm để tránh nắng.", "Nhớ mang theo nước.", "Gửi xe ngay cổng, khá tiện.", "Buổi chiều có hoàng hôn đẹp.",
        "Cuối tuần nên đặt chỗ trước.", "",
    ];

    private static readonly string[][] ReviewTexts =
    [
        ["Không hài lòng, phục vụ chậm.", "Không như quảng cáo."],
        ["Hơi thất vọng so với hình ảnh.", "Giá cao so với chất lượng."],
        ["Bình thường, không có gì đặc biệt.", "Tạm được, chỗ gửi xe hơi chật."],
        ["Khá ổn, nên ghé thử.", "Đẹp, chỉ hơi đông vào cuối tuần.", "Trải nghiệm tốt, giá hợp lý."],
        ["Rất tuyệt vời, nhất định sẽ quay lại.", "Không gian đẹp, phục vụ chu đáo.", "Đáng đồng tiền, rất thích."],
    ];

    private static readonly string[] CommentTexts =
    [
        "Đẹp quá!", "Lưu lại để cuối tuần đi.", "Chỗ này mình cũng thích lắm.", "Giá vé bao nhiêu vậy bạn?", "Hôm nào rủ mình đi với nha.",
        "Ảnh đẹp ghê.",
    ];

    private static readonly string[] ReportDetails = ["Nội dung quảng cáo", "Thông tin không đúng sự thật", "Ngôn từ không phù hợp"];
}
