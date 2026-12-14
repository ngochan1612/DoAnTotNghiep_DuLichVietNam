using FluentAssertions;
using TourV.Application.Itineraries;

namespace TourV.UnitTests.Itineraries;

/// <summary>LT01: places to stay near a day's stops, ranked from community ratings, distance and room prices.</summary>
public class LodgingRankerTests
{
    private static LodgingCandidate C(int id, double km, double bayes, long? price = null) =>
        new(new Guid(id, 0, 0, new byte[8]), km, bayes, price);

    [Fact]
    public void Score_weights_quality_and_nearness()
    {
        LodgingRanker.Score(5, 0).Should().BeApproximately(1.0, 1e-9);
        LodgingRanker.Score(0, 0).Should().BeApproximately(0.4, 1e-9);
        LodgingRanker.Score(5, LodgingRanker.DistanceHalfKm).Should().BeApproximately(0.6 + 0.2, 1e-9, "half the distance part at 3 km");
        LodgingRanker.Score(7, -1).Should().BeApproximately(1.0, 1e-9, "rating and distance are clamped");
    }

    [Fact]
    public void A_better_rated_place_a_bit_further_away_wins_over_a_poor_one_next_door()
    {
        var near = C(1, 0.2, 2.5);
        var good = C(2, 2.0, 4.6);

        LodgingRanker.Rank([near, good], null).Select(c => c.PlaceId).Should().Equal(good.PlaceId, near.PlaceId);
    }

    [Fact]
    public void Same_rating_the_nearer_place_comes_first()
    {
        var far = C(1, 6, 4);
        var near = C(2, 1, 4);

        LodgingRanker.Rank([far, near], null).First().Should().Be(near);
    }

    [Fact]
    public void Price_limit_removes_only_places_with_a_known_higher_room_price()
    {
        var cheap = C(1, 1, 4, 400_000);
        var dear = C(2, 1, 4.8, 1_500_000);
        var unknown = C(3, 1, 4.2);
        var exact = C(4, 1, 3, 1_000_000);

        var ranked = LodgingRanker.Rank([cheap, dear, unknown, exact], 1_000_000);

        ranked.Should().NotContain(dear);
        ranked.Should().Contain([cheap, unknown, exact], "no price report yet is not a reason to hide a place");
        LodgingRanker.Rank([cheap, dear, unknown], null).Should().HaveCount(3, "no limit keeps every place");
    }

    [Fact]
    public void Keeps_the_top_five_by_default()
    {
        var many = Enumerable.Range(1, 9).Select(i => C(i, i, 4)).ToList();

        var ranked = LodgingRanker.Rank(many, null);

        ranked.Should().HaveCount(LodgingRanker.PerDay);
        ranked.Select(c => c.DistanceKm).Should().Equal(1, 2, 3, 4, 5);
    }

    [Fact]
    public void Ties_are_broken_by_id_so_the_order_is_stable()
    {
        var b = C(2, 1, 4);
        var a = C(1, 1, 4);

        LodgingRanker.Rank([b, a], null).Should().Equal(a, b);
    }

    [Fact]
    public void Centre_is_the_mean_of_the_day_stops()
    {
        LodgingRanker.Centre([(10.0, 106.0), (10.5, 106.5)]).Should().Be((10.25, 106.25));
        LodgingRanker.Centre([]).Should().BeNull("a day without stops gets no suggestions");
    }
}
