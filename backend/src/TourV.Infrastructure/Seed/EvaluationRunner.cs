using System.Diagnostics;
using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TourV.Application.Ai;
using TourV.Application.Itineraries;
using TourV.Application.Recommendations;
using TourV.Domain.Common;
using TourV.Domain.Places;
using TourV.Infrastructure.Persistence;

namespace TourV.Infrastructure.Seed;

/// <summary>
/// Measurements for the evaluation chapter (docs/metrics.md), run as console commands:
/// Precision@K of AI01, km saved by ST05, JSON validity and response time of AI02.
/// Each method returns a Markdown section.
/// </summary>
public sealed class EvaluationRunner(AppDbContext db, IOptions<RecommendationWeights> weights, IServiceProvider services, TimeProvider clock)
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private const int HcmProvinceId = 79;

    // ---------------------------------------------------------------- AI01: Precision@K

    /// <summary>
    /// Time split: the 80 % oldest check-ins are the history, the 20 % newest are the truth. For each demo user,
    /// candidates are the places within 20 km of the last check-in of the history, minus the places already visited
    /// (same rule as AI01). Features (popularity, Bayesian rating, followees) only use the history.
    /// </summary>
    public async Task<string> RecommendationsAsync(int k, CancellationToken ct)
    {
        const double radiusKm = 20;
        var places = await db.Places.AsNoTracking().Where(p => p.Status == PlaceStatus.Approved && !p.Category.IsEmergency)
            .Select(p => new { p.Id, p.CategoryId, Lat = p.Location.Y, Lng = p.Location.X, Tags = p.Tags.Select(t => t.TagId).ToList() })
            .ToListAsync(ct);
        var placeById = places.ToDictionary(p => p.Id);
        var checkIns = (await db.CheckIns.AsNoTracking()
                .Select(c => new { c.UserId, c.PlaceId, c.CheckedInAt, Lat = c.Location.Y, Lng = c.Location.X }).ToListAsync(ct))
            .Where(c => placeById.ContainsKey(c.PlaceId)).ToList();
        if (checkIns.Count < 100) return "_Chưa đủ check-in để đánh giá (chạy seed-demo trước)._";
        var reviews = await db.Reviews.AsNoTracking().Select(r => new { r.UserId, r.PlaceId, r.Rating, r.CreatedAt }).ToListAsync(ct);
        var postPlaces = await (from pp in db.PostPlaces.AsNoTracking()
                                join p in db.Posts on pp.PostId equals p.Id
                                select new { pp.PlaceId, p.CreatedAt }).ToListAsync(ct);
        var follows = await db.Follows.AsNoTracking().Select(f => new { f.FollowerId, f.FolloweeId }).ToListAsync(ct);
        var interests = (await db.UserInterests.AsNoTracking().Select(i => new { i.UserId, i.TagId }).ToListAsync(ct))
            .GroupBy(i => i.UserId).ToDictionary(g => g.Key, g => g.Select(x => x.TagId).ToList());
        var demoUsers = await db.Users.AsNoTracking().Where(u => u.Email != null && u.Email.EndsWith("@" + DemoDataSeeder.EmailDomain))
            .Select(u => u.Id).ToListAsync(ct);

        var ordered = checkIns.Select(c => c.CheckedInAt).Order().ToList();
        var cutoff = ordered[(int)(ordered.Count * 0.8)];
        var history = checkIns.Where(c => c.CheckedInAt < cutoff).ToList();
        var future = checkIns.Where(c => c.CheckedInAt >= cutoff).ToList();

        var popularity = history.GroupBy(c => c.PlaceId).ToDictionary(g => g.Key, g => g.Count());
        var posts = postPlaces.Where(p => p.CreatedAt < cutoff).GroupBy(p => p.PlaceId).ToDictionary(g => g.Key, g => g.Count());
        var pastReviews = reviews.Where(r => r.CreatedAt < cutoff).ToList();
        var globalMean = pastReviews.Count > 0 ? pastReviews.Average(r => r.Rating) : 3.5;
        var bayes = pastReviews.GroupBy(r => r.PlaceId)
            .ToDictionary(g => g.Key, g => BayesianRating.Score(g.Count(), g.Average(x => x.Rating), globalMean));
        // Places each user "liked" in the history (checked in, or rated ≥ 4), for S5.
        var liked = history.Select(c => (c.UserId, c.PlaceId)).Concat(pastReviews.Where(r => r.Rating >= 4).Select(r => (r.UserId, r.PlaceId)))
            .GroupBy(x => x.UserId).ToDictionary(g => g.Key, g => g.Select(x => x.PlaceId).ToHashSet());
        var followees = follows.GroupBy(f => f.FollowerId).ToDictionary(g => g.Key, g => g.Select(f => f.FolloweeId).ToList());
        var historyByUser = history.GroupBy(c => c.UserId).ToDictionary(g => g.Key, g => g.OrderBy(c => c.CheckedInAt).ToList());
        var futureByUser = future.GroupBy(c => c.UserId).ToDictionary(g => g.Key, g => g.Select(c => c.PlaceId).ToHashSet());

        var w = weights.Value;
        var variants = new (string Name, RecommendationWeights? Weights)[]
        {
            ($"Công thức AI01 theo đặc tả ({Label(w)})", w),
            ("Chỉ sở thích (S1)", new RecommendationWeights { Interest = 1, Distance = 0, Quality = 0, Popularity = 0, Social = 0 }),
            ("Chỉ khoảng cách (S2)", new RecommendationWeights { Interest = 0, Distance = 1, Quality = 0, Popularity = 0, Social = 0 }),
            ("Chỉ phổ biến (S4)", new RecommendationWeights { Interest = 0, Distance = 0, Quality = 0, Popularity = 1, Social = 0 }),
            ("Ngẫu nhiên", null),
        };
        var cases = new List<(HashSet<Guid> Truth, List<CandidateFeatures> Candidates, UserTaste Taste)>();
        foreach (var user in demoUsers)
        {
            if (!historyByUser.TryGetValue(user, out var past) || past.Count < 5) continue;
            var seen = past.Select(c => c.PlaceId).ToHashSet();
            if (!futureByUser.TryGetValue(user, out var next)) continue;
            var truth = next.Where(id => !seen.Contains(id)).ToHashSet();
            if (truth.Count == 0) continue;

            // Position = where the user usually is (median of past check-ins), like "Quanh tôi" in the app.
            var lat = Median(past.Select(c => c.Lat));
            var lng = Median(past.Select(c => c.Lng));
            var friends = followees.GetValueOrDefault(user) ?? [];
            var social = friends.SelectMany(f => liked.GetValueOrDefault(f) ?? []).GroupBy(id => id).ToDictionary(g => g.Key, g => g.Count());
            var candidates = places
                .Where(p => !seen.Contains(p.Id))
                .Select(p => (p, d: Geo.HaversineMeters(lat, lng, p.Lat, p.Lng) / 1000))
                .Where(x => x.d <= radiusKm)
                .Select(x => new CandidateFeatures(x.p.Id, x.p.Tags, x.p.CategoryId, x.d, bayes.GetValueOrDefault(x.p.Id, globalMean),
                    popularity.GetValueOrDefault(x.p.Id), 0, posts.GetValueOrDefault(x.p.Id), social.GetValueOrDefault(x.p.Id)))
                .ToList();
            if (candidates.Count < k) continue;
            cases.Add((truth, candidates, new UserTaste(interests.GetValueOrDefault(user) ?? [],
                PlaceRecommender.FavouriteCategories(past.Select(c => placeById[c.PlaceId].CategoryId)), friends.Count)));
        }
        if (cases.Count < 4) return "_Không có đủ người dùng mẫu để đánh giá._";

        var random = new Random(2026);
        // P@5, P@K, Recall@K, HitRate@K averaged over the users.
        double[] Evaluate(IReadOnlyList<(HashSet<Guid> Truth, List<CandidateFeatures> Candidates, UserTaste Taste)> set, RecommendationWeights? vw)
        {
            var t = new double[4];
            foreach (var (truth, candidates, taste) in set)
            {
                var top = vw is not null
                    ? PlaceRecommender.Rank(candidates, taste, vw, k).Select(s => s.PlaceId).ToList()
                    : candidates.OrderBy(_ => random.Next()).Take(k).Select(c => c.PlaceId).ToList();
                var hitsK = top.Count(truth.Contains);
                t[0] += top.Take(5).Count(truth.Contains) / 5.0;
                t[1] += hitsK / (double)k;
                t[2] += hitsK / (double)truth.Count;
                t[3] += hitsK > 0 ? 1 : 0;
            }
            return t.Select(x => x / set.Count).ToArray();
        }
        string Row(string name, double[] m) => string.Create(Inv, $"| {name} | {m[0]:0.000} | {m[1]:0.000} | {m[2]:0.000} | {m[3]:0.000} |");
        static string Label(RecommendationWeights x) =>
            string.Create(Inv, $"{x.Interest:0.##}/{x.Distance:0.##}/{x.Quality:0.##}/{x.Popularity:0.##}/{x.Social:0.##}");

        var sb = new StringBuilder();
        sb.AppendLine(Inv, $"Tách theo thời gian tại {VietnamTime.ToLocal(cutoff):dd/MM/yyyy}: {history.Count:N0} check-in lịch sử, {future.Count:N0} check-in kiểm tra. " +
                           $"Đánh giá {cases.Count} người dùng mẫu; trung bình {cases.Average(c => c.Truth.Count):0.0} địa điểm mới cần đoán và " +
                           $"{cases.Average(c => c.Candidates.Count):N0} ứng viên trong bán kính {radiusKm} km quanh vị trí quen thuộc của người dùng.");
        sb.AppendLine();
        sb.AppendLine(Inv, $"| Phương pháp (trọng số S1/S2/S3/S4/S5) | P@5 | P@{k} | Recall@{k} | HitRate@{k} |");
        sb.AppendLine("|---|---:|---:|---:|---:|");
        foreach (var (name, vw) in variants) sb.AppendLine(Row(name, Evaluate(cases, vw)));

        // Weights are in config (Recommendation:Weights): grid search on half of the users, measured on the other half.
        var tune = cases.Where((_, i) => i % 2 == 0).ToList();
        var check = cases.Where((_, i) => i % 2 == 1).ToList();
        var grid = (from s1 in new[] { 0, 0.15, 0.35 }
                    from s2 in new[] { 0, 0.1, 0.25, 0.5 }
                    from s3 in new[] { 0, 0.2 }
                    from s4 in new[] { 0.1, 0.3, 0.5 }
                    from s5 in new[] { 0, 0.1, 0.2 }
                    select new RecommendationWeights { Interest = s1, Distance = s2, Quality = s3, Popularity = s4, Social = s5 }).ToList();
        var best = grid.Select(g => (Weights: g, Score: Evaluate(tune, g)[1])).OrderByDescending(x => x.Score).First().Weights;
        sb.AppendLine();
        sb.AppendLine(Inv, $"Dò {grid.Count} bộ trọng số trên {tune.Count} người dùng, đo trên {check.Count} người dùng còn lại:");
        sb.AppendLine();
        sb.AppendLine(Inv, $"| Bộ trọng số (đo trên nửa kiểm tra) | P@5 | P@{k} | Recall@{k} | HitRate@{k} |");
        sb.AppendLine("|---|---:|---:|---:|---:|");
        sb.AppendLine(Row($"Mặc định theo đặc tả ({Label(w)})", Evaluate(check, w)));
        sb.AppendLine(Row($"Tốt nhất khi dò ({Label(best)})", Evaluate(check, best)));
        return sb.ToString();
    }

    private static double Median(IEnumerable<double> values)
    {
        var sorted = values.Order().ToList();
        return sorted.Count == 0 ? 0 : sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : (sorted[sorted.Count / 2 - 1] + sorted[sorted.Count / 2]) / 2;
    }

    // ---------------------------------------------------------------- ST05: km saved

    /// <summary>
    /// Random day plans in TP.HCM (places within 10 km of each other, in the order they were "added"), optimised
    /// with the real opening hours: km before/after, time, method, plans with warnings.
    /// </summary>
    public async Task<string> RoutesAsync(int runsPerSize, CancellationToken ct)
    {
        var places = await db.Places.AsNoTracking()
            .Where(p => p.Status == PlaceStatus.Approved && !p.Category.IsEmergency && p.ProvinceId == HcmProvinceId)
            .Select(p => new { p.Id, p.Name, Lat = p.Location.Y, Lng = p.Location.X, p.OpeningHours })
            .ToListAsync(ct);
        if (places.Count < 20) return "_Chưa có đủ địa điểm TP.HCM._";
        var random = new Random(2026);
        var start = new DateTime(2026, 12, 5, 8, 0, 0); // a Saturday, 08:00
        var sb = new StringBuilder();
        sb.AppendLine(Inv, $"{runsPerSize} lịch trình ngẫu nhiên cho mỗi cỡ, các điểm cách nhau ≤ 10 km ở TP.HCM, lưu lại 60 phút mỗi điểm, bắt đầu 08:00, có giờ mở cửa thật (OSM).");
        sb.AppendLine();
        sb.AppendLine("| Số điểm | Thuật toán | Km ban đầu (TB) | Km sau tối ưu (TB) | Tiết kiệm TB | Tiết kiệm trung vị | Thời gian TB | Thời gian max | Có cảnh báo giờ mở cửa |");
        sb.AppendLine("|---:|---|---:|---:|---:|---:|---:|---:|---:|");
        foreach (var size in new[] { 4, 6, 8, 10, 12, 15 })
        {
            var rows = new List<(RouteResult Result, double Ms)>();
            for (var run = 0; rows.Count < runsPerSize && run < runsPerSize * 5; run++)
            {
                var first = places[random.Next(places.Count)];
                var near = places.Where(p => p.Id != first.Id && Geo.HaversineMeters(first.Lat, first.Lng, p.Lat, p.Lng) <= 10_000).ToList();
                if (near.Count < size - 1) continue;
                var stops = near.OrderBy(_ => random.Next()).Take(size - 1).Prepend(first).OrderBy(_ => random.Next())
                    .Select(p => new RouteStop(p.Id, p.Name, p.Lat, p.Lng, 60, WeeklyOpeningHours.FromJson(p.OpeningHours))).ToList();
                var sw = Stopwatch.StartNew();
                var result = RouteOptimizer.Optimize(new RouteRequest(stops, start));
                sw.Stop();
                rows.Add((result, sw.Elapsed.TotalMilliseconds));
            }
            if (rows.Count == 0) continue;
            var saved = rows.Select(x => x.Result.SavedPercent).Order().ToList();
            sb.AppendLine(Inv, $"| {size} | {rows[0].Result.Method} | {rows.Average(x => x.Result.KmBefore):0.0} | {rows.Average(x => x.Result.KmAfter):0.0} | " +
                               $"{saved.Average():0.0} % | {saved[saved.Count / 2]:0.0} % | {rows.Average(x => x.Ms):0.0} ms | {rows.Max(x => x.Ms):0.0} ms | " +
                               $"{100.0 * rows.Count(x => x.Result.Warnings.Count > 0) / rows.Count:0} % |");
        }
        return sb.ToString();
    }

    // ---------------------------------------------------------------- AI02: JSON validity and response time

    /// <summary>Calls the real model through ItineraryDraftService (same path as the app) and reads AiRequestLogs.</summary>
    public async Task<string> AiAsync(int runs, CancellationToken ct)
    {
        var started = clock.GetUtcNow().UtcDateTime;
        // Demo accounts that have not used the AI in the last hour (limit of 10 requests per hour and user).
        var hourAgo = started.AddHours(-1);
        var users = await db.Users.AsNoTracking().Where(u => u.Email != null && u.Email.EndsWith("@" + DemoDataSeeder.EmailDomain))
            .Where(u => !db.AiRequestLogs.Any(l => l.UserId == u.Id && l.CreatedAt > hourAgo))
            .OrderBy(u => u.Email).Select(u => u.Id).Take(Math.Max(1, (runs + 9) / 10)).ToListAsync(ct);
        if (users.Count == 0) return "_Chạy seed-demo trước (cần tài khoản mẫu)._";
        var provinceCandidates = new[] { HcmProvinceId, 1, 68, 48, 56, 22, 46 };
        var provinces = new List<int>();
        var placeCount = new Dictionary<int, int>();
        foreach (var id in provinceCandidates)
        {
            placeCount[id] = await db.Places.CountAsync(p => p.ProvinceId == id && p.Status == PlaceStatus.Approved && !p.Category.IsEmergency, ct);
            if (placeCount[id] >= 6) provinces.Add(id);
        }
        var names = await db.Provinces.AsNoTracking().Where(p => provinces.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name, ct);
        var startDate = VietnamTime.Today(clock).AddDays(7);
        var failures = new List<string>();
        int placesAsked = 0, placesGot = 0, complete = 0;
        for (var i = 0; i < runs; i++)
        {
            // Half of the runs in TP.HCM (many places), the others spread over the provinces with attractions.
            var province = i % 2 == 0 || provinces.Count == 1 ? HcmProvinceId : provinces[1 + i / 2 % (provinces.Count - 1)];
            var request = new ItineraryDraftRequest(province, startDate, 1 + i % 3, (TripPace)(i % 3), null);
            using var scope = services.CreateScope();
            try
            {
                var draft = await scope.ServiceProvider.GetRequiredService<IItineraryDraftService>().DraftAsync(users[i % users.Count], request, ct);
                // Same rule as the service: never more places per day than the candidate list allows.
                var candidates = Math.Min(ItineraryDraftService.CandidateCount, placeCount[province]);
                var perDay = Math.Max(1, Math.Min(ItineraryDraftService.ItemsPerDay(request.Pace), candidates / request.Days));
                var asked = request.Days * perDay;
                // Only the places chosen by the model count (the backend completes short days afterwards).
                var got = draft.Meta.ModelItems;
                placesAsked += asked;
                placesGot += got;
                if (draft.Days.All(d => d.Items.Count(i => i.Note != TourV.Application.Common.Messages.AiFilledNote) >= Math.Max(1, perDay - 1))) complete++;
                Console.WriteLine(string.Create(Inv, $"  run {i + 1}/{runs}: {names.GetValueOrDefault(province)} {request.Days} ngày: {got}/{asked} địa điểm, {draft.Meta.Attempts} lần gọi"));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                failures.Add(ex.Message);
                Console.WriteLine(string.Create(Inv, $"  run {i + 1}/{runs}: {names.GetValueOrDefault(province)} {request.Days} ngày: {ex.Message}"));
            }
        }

        var logs = await db.AiRequestLogs.AsNoTracking().Where(l => l.CreatedAt >= started).ToListAsync(ct);
        if (logs.Count == 0) return "_Không có lượt gọi nào được ghi nhận._";
        var latencies = logs.Select(l => l.LatencyMs / 1000.0).Order().ToList();
        var returned = logs.Sum(l => l.ItemsReturned);
        var removed = logs.Sum(l => l.ItemsRemoved);
        var sb = new StringBuilder();
        sb.AppendLine(Inv, $"Mô hình `{logs[0].Model}`, {logs.Count} yêu cầu lập lịch trình (1–3 ngày, 3 nhịp độ; tỉnh: {string.Join(", ", provinces.Select(p => names.GetValueOrDefault(p)))}).");
        sb.AppendLine();
        sb.AppendLine("| Chỉ số | Giá trị |");
        sb.AppendLine("|---|---:|");
        sb.AppendLine(Inv, $"| Thành công (JSON hợp lệ sau tối đa 2 lần gọi lại) | {100.0 * logs.Count(l => l.Success) / logs.Count:0.0} % |");
        sb.AppendLine(Inv, $"| JSON hợp lệ ngay lần gọi đầu | {100.0 * logs.Count(l => l.JsonValidFirstTry) / logs.Count:0.0} % |");
        sb.AppendLine(Inv, $"| Số lần gọi trung bình mỗi yêu cầu | {logs.Average(l => l.Attempts):0.00} |");
        sb.AppendLine(Inv, $"| placeId hợp lệ (giữ lại / tổng) | {(returned + removed == 0 ? 0 : 100.0 * returned / (returned + removed)):0.0} % ({returned}/{returned + removed}) |");
        if (placesAsked > 0)
        {
            sb.AppendLine(Inv, $"| Địa điểm nhận được / yêu cầu | {100.0 * placesGot / placesAsked:0.0} % ({placesGot}/{placesAsked}) |");
            sb.AppendLine(Inv, $"| Lịch trình đủ địa điểm mỗi ngày (thiếu tối đa 1) | {100.0 * complete / runs:0.0} % |");
        }
        sb.AppendLine(Inv, $"| Thời gian phản hồi trung bình | {latencies.Average():0.0} s |");
        sb.AppendLine(Inv, $"| Thời gian phản hồi trung vị / P95 | {latencies[latencies.Count / 2]:0.0} s / {latencies[Math.Clamp((int)Math.Ceiling(0.95 * latencies.Count) - 1, 0, latencies.Count - 1)]:0.0} s |");
        if (failures.Count > 0) sb.AppendLine().AppendLine(Inv, $"Lỗi: {string.Join("; ", failures.Distinct().Take(3))}");
        return sb.ToString();
    }
}
