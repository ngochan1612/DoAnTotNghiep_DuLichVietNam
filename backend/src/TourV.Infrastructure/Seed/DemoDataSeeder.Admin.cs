using Bogus;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TourV.Application.Common;
using TourV.Domain.Common;
using TourV.Domain.Journal;
using TourV.Domain.Places;
using TourV.Domain.Prices;
using TourV.Domain.Social;

namespace TourV.Infrastructure.Seed;

public sealed record AdminDemoResult(int CheckIns, int Reviews, int Posts, int PendingPlaces, int PendingReports, int FlaggedPrices);

/// <summary>
/// Demo data for the admin site (QT01–QT05), on top of the Bogus demo data. Idempotent: it only fills what is missing,
/// so running it again (seed-demo, seed-admin-demo, API start) adds nothing, and the next day it tops up the new days.
/// <list type="bullet">
/// <item>QT01: every local day of the last <see cref="AdminDemoDays"/> days has at least <see cref="MinCheckInsPerDay"/>
/// check-ins, <see cref="MinPostsPerDay"/> post and <see cref="MinReviewsPerDay"/> review, so the 7/30/90-day charts are never
/// empty (the demo data stops on the day it was generated). Same rules as the app: check-in ≤ 300 m and once a day per
/// place, one review per user and place, a post has ≥ 1 approved place.</item>
/// <item>QT04: at least <see cref="MinPendingPlaces"/> place proposals waiting for approval.</item>
/// <item>QT03: at least <see cref="MinPendingReports"/> pending violation reports and <see cref="MinFlaggedPrices"/> price reports
/// flagged as unusually high (&gt; 3 × median) waiting for moderation.</item>
/// </list>
/// Needs the demo accounts (seed-demo); does nothing without them.
/// </summary>
public sealed partial class DemoDataSeeder
{
    public const int AdminDemoDays = 183;
    public const int MinCheckInsPerDay = 6;
    public const int MinPostsPerDay = 1;
    public const int MinReviewsPerDay = 1;
    public const int MinPendingPlaces = 4;
    public const int MinPendingReports = 4;
    public const int MinFlaggedPrices = 3;

    /// <summary>
    /// Rows a day still needs: none when it already has <paramref name="floor"/>, otherwise up to a target between the floor
    /// and 1.6 × the floor (× 1.5 on weekends) fixed by the date, so the series looks natural and a second run adds nothing.
    /// </summary>
    public static int MissingForDay(DateOnly day, int existing, int floor)
    {
        if (existing >= floor) return 0;
        var r = new Randomizer(day.DayNumber);
        var weekend = day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? 1.5 : 1.0;
        var target = (int)Math.Round(floor * weekend * r.Double(1.0, 1.6));
        return Math.Max(target, floor) - existing;
    }

    private sealed record DemoProposal(string Name, string Category, double Lat, double Lng, string Address, string Description);

    /// <summary>User proposals (DD05) for the approval queue, in TP.HCM. Demo data: never shown before an admin approves them.</summary>
    private static readonly DemoProposal[] Proposals =
    [
        new("Cà phê sân thượng ngắm phố Hồ Tùng Mậu", "cafe", 10.77315, 106.70402, "Đường Hồ Tùng Mậu, TP. Hồ Chí Minh",
            "Quán cà phê trên sân thượng, nhìn ra phố đi bộ, mở cửa đến 22 giờ."),
        new("Bánh mì chợ đêm Bàn Cờ", "food", 10.77241, 106.68153, "Khu chợ Bàn Cờ, TP. Hồ Chí Minh",
            "Xe bánh mì bán từ chiều tối, có pate tự làm."),
        new("Vườn hoa ven kênh Nhiêu Lộc đoạn Lê Văn Sỹ", "nature", 10.79052, 106.68801, "Đường Hoàng Sa, TP. Hồ Chí Minh",
            "Đoạn bờ kênh trồng nhiều hoa, có ghế đá, đi dạo buổi chiều mát."),
        new("Tiệm sách cũ hẻm Trần Quang Khải", "culture-history", 10.79151, 106.69052, "Đường Trần Quang Khải, TP. Hồ Chí Minh",
            "Tiệm sách cũ nhỏ trong hẻm, nhiều sách xưa về Sài Gòn."),
        new("Điểm ngắm hoàng hôn bờ sông Ba Son", "sightseeing", 10.78602, 106.70905, "Đường Tôn Đức Thắng, TP. Hồ Chí Minh",
            "Bãi cỏ ven sông, ngắm hoàng hôn và cầu Ba Son lên đèn."),
        new("Quán ốc khuya đường Vĩnh Khánh", "food", 10.76048, 106.70398, "Đường Vĩnh Khánh, TP. Hồ Chí Minh",
            "Quán ốc vỉa hè mở đến khuya, giá bình dân."),
    ];

    public async Task<AdminDemoResult?> TopUpAdminDemoAsync(CancellationToken ct)
    {
        var demoUsers = await db.Users.AsNoTracking()
            .Where(u => !u.IsDeleted && u.Email != null && u.Email.EndsWith("@" + EmailDomain))
            .Select(u => new { u.Id, u.CreatedAt }).ToListAsync(ct);
        if (demoUsers.Count < 10)
        {
            logger.LogInformation("Admin demo data skipped: run seed-demo first");
            return null;
        }
        var now = clock.GetUtcNow().UtcDateTime;
        var today = VietnamTime.Today(clock);
        var firstDay = today.AddDays(-(AdminDemoDays - 1));
        var since = firstDay.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc) - VietnamTime.Offset;
        // Same seed every day: reproducible, different from the main demo data
        var r = new Randomizer(DemoDataSeeder.Options(config).RandomSeed + today.DayNumber);

        var places = await db.Places.AsNoTracking()
            .Where(p => p.Status == PlaceStatus.Approved && !p.IsDeleted && !p.Category.IsEmergency && p.ProvinceId == HcmProvinceId)
            .OrderByDescending(p => p.RatingCount).ThenBy(p => p.Id).Take(400)
            .Select(p => new PlaceInfo(p.Id, p.Name, p.CategoryId, p.Category.Code, p.ProvinceId, p.Location.Y, p.Location.X, new List<int>(),
                p.Images.OrderBy(i => i.DisplayOrder).Select(i => i.Url).FirstOrDefault(), p.Description != null))
            .ToListAsync(ct);
        if (places.Count < 20) return null;
        var weights = places.Select((_, i) => 1.0 / Math.Sqrt(i + 1)).ToArray(); // popular places more often

        // ---- QT01: check-ins, reviews and posts for the days below the floor
        var checkInDays = await db.CheckIns.AsNoTracking().Where(c => c.CheckedInAt >= since)
            .GroupBy(c => c.LocalDate).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        var postTimes = await db.Posts.AsNoTracking().Where(p => p.CreatedAt >= since).Select(p => p.CreatedAt).ToListAsync(ct);
        var reviewTimes = await db.Reviews.AsNoTracking().Where(x => x.CreatedAt >= since).Select(x => x.CreatedAt).ToListAsync(ct);
        static Dictionary<DateOnly, int> ByDay(IEnumerable<DateTime> utc) =>
            utc.GroupBy(t => DateOnly.FromDateTime(VietnamTime.ToLocal(t))).ToDictionary(g => g.Key, g => g.Count());
        var postDays = ByDay(postTimes);
        var reviewDays = ByDay(reviewTimes);
        var taken = (await db.CheckIns.AsNoTracking().Where(c => c.CheckedInAt >= since).Select(c => new { c.UserId, c.PlaceId, c.LocalDate })
            .ToListAsync(ct)).Select(c => (c.UserId, c.PlaceId, c.LocalDate)).ToHashSet();
        var reviewed = (await db.Reviews.AsNoTracking().Select(x => new { x.UserId, x.PlaceId }).ToListAsync(ct))
            .Select(x => (x.UserId, x.PlaceId)).ToHashSet();

        var checkIns = new List<CheckIn>();
        var reviews = new List<Review>();
        var posts = new List<Post>();
        for (var day = firstDay; day <= today; day = day.AddDays(1))
        {
            var dayCheckIns = new List<(CheckIn CheckIn, PlaceInfo Place)>();
            for (var n = MissingForDay(day, checkInDays.GetValueOrDefault(day), MinCheckInsPerDay); n > 0; n--)
            {
                for (var attempt = 0; attempt < 10; attempt++)
                {
                    var place = places[PickIndex(r, weights)];
                    var user = r.ListItem(demoUsers);
                    var local = AtHour(r, day, place.CategoryCode);
                    var utc = DateTime.SpecifyKind(local - VietnamTime.Offset, DateTimeKind.Utc);
                    if (utc > now || utc < user.CreatedAt || !taken.Add((user.Id, place.Id, day))) continue; // once per place per day
                    var (lat, lng) = Nearby(r, place.Lat, place.Lng, r.Double(10, 250)); // ≤ 300 m
                    var checkIn = new CheckIn
                    {
                        UserId = user.Id, PlaceId = place.Id, CheckedInAt = utc, LocalDate = day, Location = Geo.Point(lat, lng),
                        DistanceMeters = Math.Round(Geo.HaversineMeters(place.Lat, place.Lng, lat, lng), 1),
                        Visibility = r.WeightedRandom(new[] { Visibility.Public, Visibility.Followers, Visibility.Private }, new[] { 0.5f, 0.4f, 0.1f }),
                        Note = r.Bool(0.2f) ? r.ArrayElement(CheckInNotes) : null, CreatedAt = utc,
                    };
                    checkIns.Add(checkIn);
                    dayCheckIns.Add((checkIn, place));
                    break;
                }
            }

            // reviews and posts come from a visit of that day (a generated check-in, else a demo user at a popular place)
            (Guid UserId, PlaceInfo Place, DateTime At)? Visit()
            {
                if (dayCheckIns.Count > 0 && r.Bool(0.8f))
                {
                    var (c, p) = r.ListItem(dayCheckIns);
                    return (c.UserId, p, c.CheckedInAt);
                }
                var place = places[PickIndex(r, weights)];
                var user = r.ListItem(demoUsers);
                var at = DateTime.SpecifyKind(AtHour(r, day, place.CategoryCode) - VietnamTime.Offset, DateTimeKind.Utc);
                return at > now || at < user.CreatedAt ? null : (user.Id, place, at);
            }

            for (var n = MissingForDay(day, reviewDays.GetValueOrDefault(day), MinReviewsPerDay); n > 0; n--)
                for (var attempt = 0; attempt < 10; attempt++)
                {
                    if (Visit() is not { } v || !reviewed.Add((v.UserId, v.Place.Id))) continue; // one review per user and place
                    var rating = (int)Math.Clamp(Math.Round(Normal(r, 4.0, 0.9)), 1, 5);
                    reviews.Add(new Review
                    {
                        UserId = v.UserId, PlaceId = v.Place.Id, Rating = rating,
                        Content = r.Bool(0.85f) ? r.ArrayElement(ReviewTexts[rating - 1]) : null,
                        CreatedAt = Min(v.At.AddMinutes(r.Int(30, 180)), now),
                    });
                    break;
                }

            for (var n = MissingForDay(day, postDays.GetValueOrDefault(day), MinPostsPerDay); n > 0; n--)
            {
                // Explore lists the newest posts first: prefer a place with a photo (a few tries) so the first screen has pictures.
                var pick = Visit();
                for (var t = 0; t < 4 && pick is { } w && w.Place.ImageUrl is null; t++) pick = Visit() ?? pick;
                if (pick is not { } v) continue;
                var created = Min(v.At.AddMinutes(r.Int(5, 90)), now);
                var post = new Post
                {
                    AuthorId = v.UserId, CreatedAt = created, Visibility = Visibility.Public,
                    Content = string.Format(r.ArrayElement(PostTemplates), v.Place.Name, r.ArrayElement(PostAdjectives), r.ArrayElement(PostTips)).Trim(),
                };
                post.Places.Add(new PostPlace { PostId = post.Id, PlaceId = v.Place.Id, Order = 0 }); // ≥ 1 approved place
                if (v.Place.ImageUrl is not null)
                    post.Images.Add(new PostImage { PostId = post.Id, Url = v.Place.ImageUrl, Width = 1200, Height = 800, Order = 0, CreatedAt = created });
                posts.Add(post);
            }
        }

        // ---- QT04: place proposals waiting for approval
        var pendingPlaces = await db.Places.CountAsync(p => p.Status == PlaceStatus.Pending && !p.IsDeleted, ct);
        var newPlaces = new List<Place>();
        if (pendingPlaces < MinPendingPlaces)
        {
            var names = Proposals.Select(p => TextNormalizer.ForSearch(p.Name)).ToList();
            var used = await db.Places.IgnoreQueryFilters().Where(p => names.Contains(p.SearchName)).Select(p => p.SearchName).ToListAsync(ct);
            var categories = await db.Categories.ToDictionaryAsync(c => c.Code, c => c.Id, ct);
            foreach (var p in Proposals.Where(p => !used.Contains(TextNormalizer.ForSearch(p.Name))).Take(MinPendingPlaces - pendingPlaces))
            {
                var place = new Place
                {
                    Location = Geo.Point(p.Lat, p.Lng), CategoryId = categories[p.Category], ProvinceId = HcmProvinceId, Address = p.Address,
                    Description = p.Description, Status = PlaceStatus.Pending, Source = PlaceSource.User,
                    CreatedByUserId = r.ListItem(demoUsers).Id, CreatedAt = now.AddHours(-r.Int(2, 96)),
                };
                place.SetName(p.Name);
                newPlaces.Add(place);
            }
        }

        // ---- QT03: pending violation reports on public demo posts
        var pendingReports = await db.Reports.CountAsync(x => x.Status == ReportStatus.Pending, ct);
        var newReports = new List<Report>();
        if (pendingReports < MinPendingReports)
        {
            var demoIds = demoUsers.Select(u => u.Id).ToList();
            var reportedPosts = db.Reports.Where(x => x.TargetType == ReportTargetType.Post).Select(x => x.TargetId);
            var candidates = await db.Posts.AsNoTracking()
                .Where(p => p.Visibility == Visibility.Public && !p.IsDeleted && demoIds.Contains(p.AuthorId) && !reportedPosts.Contains(p.Id))
                .OrderByDescending(p => p.CreatedAt).Take(50).Select(p => new { p.Id, p.AuthorId }).ToListAsync(ct);
            foreach (var post in r.Shuffle(candidates).Take(MinPendingReports - pendingReports))
            {
                Guid reporter;
                do reporter = r.ListItem(demoUsers).Id; while (reporter == post.AuthorId);
                newReports.Add(new Report
                {
                    ReporterId = reporter, TargetType = ReportTargetType.Post, TargetId = post.Id,
                    Reason = r.ArrayElement(new[] { ReportReason.Spam, ReportReason.Inappropriate, ReportReason.FalseInformation }),
                    Details = r.ArrayElement(ReportDetails), Status = ReportStatus.Pending, CreatedAt = now.AddHours(-r.Int(1, 48)),
                });
            }
        }

        // ---- QT03: price reports flagged as unusually high (> 3 × median of the approved reports of the last 6 months)
        var flagged = await db.PriceReports.CountAsync(x => x.Status == PriceReportStatus.Pending && x.FlagReason != null, ct);
        var newPrices = new List<PriceReport>();
        if (flagged < MinFlaggedPrices)
        {
            var windowStart = PriceRules.WindowStart(today);
            var groups = (await (
                    from x in db.PriceReports.AsNoTracking()
                    join p in db.Places on x.PlaceId equals p.Id
                    where x.Status == PriceReportStatus.Approved && x.PaidAt >= windowStart && p.ProvinceId == HcmProvinceId
                    select new { x.PlaceId, x.ItemType, x.ItemName, x.Price, Lat = p.Location.Y, Lng = p.Location.X })
                    .ToListAsync(ct))
                .GroupBy(x => (x.PlaceId, x.ItemType)).Where(g => g.Count() >= PriceRules.MinReportsForStats).ToList();
            foreach (var g in r.Shuffle(groups).Take(MinFlaggedPrices - flagged))
            {
                var median = PriceStatistics.Compute(g.Select(x => x.Price).ToList())!.Median;
                var price = (long)Math.Round(median * r.Double(3.4, 4.5) / 1000) * 1000;
                var (lat, lng) = Nearby(r, g.First().Lat, g.First().Lng, r.Double(20, 220));
                newPrices.Add(new PriceReport
                {
                    PlaceId = g.Key.PlaceId, UserId = r.ListItem(demoUsers).Id, ItemType = g.Key.ItemType, ItemName = g.First().ItemName,
                    Price = price, PaidAt = today.AddDays(-r.Int(0, 3)), Location = Geo.Point(lat, lng),
                    DistanceMeters = Math.Round(Geo.HaversineMeters(g.First().Lat, g.First().Lng, lat, lng), 1),
                    Status = PriceReportStatus.Pending, FlagReason = Messages.PriceFlagReason(PriceRules.ModerationFactor),
                    CreatedAt = now.AddHours(-r.Int(1, 48)),
                });
            }
        }

        db.ChangeTracker.AutoDetectChangesEnabled = false;
        try
        {
            await SaveAsync(checkIns, ct);
            await SaveAsync(reviews, ct);
            await SaveAsync(posts, ct);
            await SaveAsync(newPlaces, ct);
            await SaveAsync(newReports, ct);
            await SaveAsync(newPrices, ct);
        }
        finally
        {
            db.ChangeTracker.AutoDetectChangesEnabled = true;
        }
        if (reviews.Count > 0)
            await db.Database.ExecuteSqlRawAsync("""
                UPDATE p SET p.RatingCount = s.Cnt, p.RatingAverage = s.Average
                FROM Places p JOIN (SELECT PlaceId, COUNT(*) AS Cnt, AVG(CAST(Rating AS float)) AS Average FROM Reviews GROUP BY PlaceId) s ON s.PlaceId = p.Id
                """, ct);

        var result = new AdminDemoResult(checkIns.Count, reviews.Count, posts.Count, newPlaces.Count, newReports.Count, newPrices.Count);
        logger.LogInformation("Admin demo data topped up: {Result}", result);
        return result;
    }
}
