using Microsoft.EntityFrameworkCore;
using TourV.Application.Abstractions;
using TourV.Application.Common;
using TourV.Domain.Common;
using TourV.Domain.Places;
using TourV.Domain.Prices;
using TourV.Domain.Social;

namespace TourV.Application.Social;

public sealed record ContributionCountsDto(int CheckIns, int Provinces, int ApprovedPrices, int Reviews, int ApprovedProposals, int PublicPosts)
{
    public static ContributionCountsDto From(ContributionCounts c) =>
        new(c.CheckIns, c.Provinces, c.ApprovedPrices, c.Reviews, c.ApprovedProposals, c.PublicPosts);
}

public sealed record BadgeDto(BadgeKind Kind, int Level, int MaxLevel, int Value, int? NextTarget);

public sealed record UserBadgesDto(Guid UserId, int Score, ContributionCountsDto Counts, IReadOnlyList<BadgeDto> Badges);

public enum LeaderboardPeriod : byte { Month = 0, All = 1 }

public sealed record LeaderboardEntryDto(int Rank, UserSummaryDto User, int Score, ContributionCountsDto Counts, bool IsMe);

/// <summary>Me: the viewer's own row when it is not in the top list (null when the viewer has no points or is hidden).</summary>
public sealed record LeaderboardDto(int? ProvinceId, LeaderboardPeriod Period, int Days, IReadOnlyList<LeaderboardEntryDto> Entries,
    LeaderboardEntryDto? Me);

/// <summary>Badges on the profile and the contributor leaderboard per province (decided 2026-12-06).</summary>
public interface IContributionService
{
    Task<UserBadgesDto> BadgesAsync(Guid userId, Guid? viewer, CancellationToken ct);
    Task<LeaderboardDto> LeaderboardAsync(Guid? viewer, int? provinceId, LeaderboardPeriod period, CancellationToken ct);
}

/// <summary>
/// Privacy: check-ins of another user count only when Public (as on the footprint map); users who turned off "Searchable"
/// (TK05), deleted users and users blocked either way are not on the leaderboard. Only counts are shown, never places.
/// </summary>
public sealed class ContributionService(IAppDbContext db, TimeProvider clock) : IContributionService
{
    public const int Top = 20;
    public const int MonthDays = 30;

    public async Task<UserBadgesDto> BadgesAsync(Guid userId, Guid? viewer, CancellationToken ct)
    {
        if (!await db.Users.AnyAsync(u => u.Id == userId && !u.IsDeleted, ct)
            || (viewer is { } who && who != userId && await PostQueries.BlockedWith(db, who).ContainsAsync(userId, ct))) // XH09, both ways
            throw AppException.NotFound(Messages.UserNotFound);

        var own = viewer == userId;
        var checkIns = db.CheckIns.AsNoTracking().Where(c => c.UserId == userId && (own || c.Visibility == Visibility.Public));
        var counts = new ContributionCounts(
            CheckIns: await checkIns.CountAsync(ct),
            Provinces: await (from c in checkIns join p in db.Places on c.PlaceId equals p.Id where p.ProvinceId != null select p.ProvinceId)
                .Distinct().CountAsync(ct),
            ApprovedPrices: await db.PriceReports.CountAsync(r => r.UserId == userId && r.Status == PriceReportStatus.Approved, ct),
            Reviews: await db.Reviews.CountAsync(r => r.UserId == userId, ct),
            ApprovedProposals: await db.Places.CountAsync(p => p.CreatedByUserId == userId && p.Source == PlaceSource.User
                                                               && p.Status == PlaceStatus.Approved && !p.IsDeleted, ct),
            PublicPosts: await db.Posts.CountAsync(p => p.AuthorId == userId && p.Visibility == Visibility.Public && !p.IsHidden && !p.IsDeleted, ct));
        // The score counts public check-ins only, as on the leaderboard; badges on one's own page may count them all.
        var scoreCounts = own
            ? counts with { CheckIns = await db.CheckIns.CountAsync(c => c.UserId == userId && c.Visibility == Visibility.Public, ct) }
            : counts;
        return new UserBadgesDto(userId, ContributionScore.Of(scoreCounts), ContributionCountsDto.From(counts),
            Badges.EvaluateAll(counts).Select(b => new BadgeDto(b.Kind, b.Level, b.MaxLevel, b.Value, b.NextTarget)).ToList());
    }

    public async Task<LeaderboardDto> LeaderboardAsync(Guid? viewer, int? provinceId, LeaderboardPeriod period, CancellationToken ct)
    {
        DateTime? since = period == LeaderboardPeriod.Month ? clock.GetUtcNow().UtcDateTime.AddDays(-MonthDays) : null;
        var places = db.Places.AsNoTracking().Where(p => provinceId == null || p.ProvinceId == provinceId);

        var checkIns = await (from c in db.CheckIns.AsNoTracking()
                              join p in places on c.PlaceId equals p.Id
                              where c.Visibility == Visibility.Public && (since == null || c.CheckedInAt >= since)
                              group c by c.UserId into g
                              select new { UserId = g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.UserId, x => x.Count, ct);
        var prices = await (from r in db.PriceReports.AsNoTracking()
                            join p in places on r.PlaceId equals p.Id
                            where r.Status == PriceReportStatus.Approved && (since == null || r.CreatedAt >= since)
                            group r by r.UserId into g
                            select new { UserId = g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.UserId, x => x.Count, ct);
        var reviews = await (from r in db.Reviews.AsNoTracking()
                             join p in places on r.PlaceId equals p.Id
                             where since == null || r.CreatedAt >= since
                             group r by r.UserId into g
                             select new { UserId = g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.UserId, x => x.Count, ct);
        var proposals = await places.Where(p => p.CreatedByUserId != null && p.Source == PlaceSource.User && p.Status == PlaceStatus.Approved
                                                && !p.IsDeleted && (since == null || p.CreatedAt >= since))
            .GroupBy(p => p.CreatedByUserId!.Value).Select(g => new { UserId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.UserId, x => x.Count, ct);
        var posts = await (from pp in db.PostPlaces.AsNoTracking()
                           join post in db.Posts on pp.PostId equals post.Id
                           join p in places on pp.PlaceId equals p.Id
                           where post.Visibility == Visibility.Public && !post.IsHidden && !post.IsDeleted && (since == null || post.CreatedAt >= since)
                           select new { post.AuthorId, post.Id }).Distinct()
            .GroupBy(x => x.AuthorId).Select(g => new { UserId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.UserId, x => x.Count, ct);

        var userIds = checkIns.Keys.Concat(prices.Keys).Concat(reviews.Keys).Concat(proposals.Keys).Concat(posts.Keys).ToHashSet();
        // Hidden: deleted, not searchable, blocked either way.
        var hidden = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)
                && (u.IsDeleted || db.UserPrivacySettings.Any(s => s.UserId == u.Id && !s.Searchable)))
            .Select(u => u.Id).ToListAsync(ct);
        if (viewer is { } me)
            hidden.AddRange(await PostQueries.BlockedWith(db, me).ToListAsync(ct));
        userIds.ExceptWith(hidden);

        var ranked = Leaderboard.Rank(userIds.Select(id => (id, new ContributionCounts(checkIns.GetValueOrDefault(id), 0,
            prices.GetValueOrDefault(id), reviews.GetValueOrDefault(id), proposals.GetValueOrDefault(id), posts.GetValueOrDefault(id)))));
        var top = ranked.Take(Top).ToList();
        var mine = viewer is { } v && top.All(r => r.UserId != v) ? ranked.FirstOrDefault(r => r.UserId == v) : null;

        var showIds = top.Select(r => r.UserId).Concat(mine is null ? Array.Empty<Guid>() : new[] { mine.UserId }).ToList();
        var users = await db.Users.AsNoTracking().Where(u => showIds.Contains(u.Id))
            .Select(u => new UserSummaryDto(u.Id, u.FullName, u.AvatarUrl)).ToDictionaryAsync(u => u.Id, ct);
        LeaderboardEntryDto Entry(LeaderboardRow r) =>
            new(r.Rank, users[r.UserId], r.Score, ContributionCountsDto.From(r.Counts), r.UserId == viewer);
        return new LeaderboardDto(provinceId, period, MonthDays, top.Where(r => users.ContainsKey(r.UserId)).Select(Entry).ToList(),
            mine is not null && users.ContainsKey(mine.UserId) ? Entry(mine) : null);
    }
}
