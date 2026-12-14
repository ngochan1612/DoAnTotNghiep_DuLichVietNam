using FluentAssertions;
using TourV.Domain.Social;

namespace TourV.UnitTests.Social;

/// <summary>Badges and contributor leaderboard (decided 2026-12-06).</summary>
public class BadgeTests
{
    private static ContributionCounts C(int checkIns = 0, int provinces = 0, int prices = 0, int reviews = 0, int proposals = 0, int posts = 0) =>
        new(checkIns, provinces, prices, reviews, proposals, posts);

    [Fact]
    public void A_badge_level_is_the_number_of_thresholds_reached()
    {
        Badges.Evaluate(BadgeKind.PriceHunter, C(prices: 4)).Should().Be(new BadgeProgress(BadgeKind.PriceHunter, 0, 3, 4, 5));
        Badges.Evaluate(BadgeKind.PriceHunter, C(prices: 5)).Level.Should().Be(1);
        Badges.Evaluate(BadgeKind.PriceHunter, C(prices: 49)).Should().Be(new BadgeProgress(BadgeKind.PriceHunter, 2, 3, 49, 50));
        Badges.Evaluate(BadgeKind.PriceHunter, C(prices: 80)).NextTarget.Should().BeNull("the highest level has no next target");
    }

    [Fact]
    public void Explorer_counts_provinces_and_tops_out_at_all_34()
    {
        Badges.Evaluate(BadgeKind.Explorer, C(checkIns: 500, provinces: 2)).Level.Should().Be(0);
        Badges.Evaluate(BadgeKind.Explorer, C(provinces: 20)).Level.Should().Be(3);
        Badges.Evaluate(BadgeKind.Explorer, C(provinces: 34)).Should().Be(new BadgeProgress(BadgeKind.Explorer, 4, 4, 34, null));
    }

    [Fact]
    public void Every_kind_is_evaluated()
    {
        Badges.EvaluateAll(ContributionCounts.Zero).Select(b => b.Kind).Should().BeEquivalentTo(Enum.GetValues<BadgeKind>());
    }

    [Fact]
    public void Score_weights_data_that_helps_other_travellers()
    {
        ContributionScore.Of(C(checkIns: 3, prices: 2, reviews: 1, proposals: 1, posts: 2)).Should().Be(3 + 10 + 3 + 10 + 4);
        ContributionScore.Of(C(provinces: 30)).Should().Be(0, "provinces only give a badge");
    }

    [Fact]
    public void Equal_scores_share_a_rank_and_zero_scores_are_left_out()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid(), d = Guid.NewGuid(), e = Guid.NewGuid();
        var rows = Leaderboard.Rank([
            (a, C(prices: 4)),             // 20
            (b, C(checkIns: 10, posts: 5)), // 20, fewer price reports → after a
            (c, C(reviews: 10)),           // 30
            (d, C(posts: 1)),              // 2
            (e, ContributionCounts.Zero),  // 0
        ]);
        rows.Select(r => (r.UserId, r.Rank, r.Score)).Should().Equal((c, 1, 30), (a, 2, 20), (b, 2, 20), (d, 4, 2));
    }
}
