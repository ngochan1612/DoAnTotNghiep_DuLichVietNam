using FluentAssertions;
using TourV.Application.Ai;
using TourV.Application.Recommendations;
using TourV.Infrastructure.Llm;

namespace TourV.UnitTests.Ai;

/// <summary>AI01 formula.</summary>
public class PlaceRecommenderTests
{
    private static CandidateFeatures Place(int[] tags, int category, double? km, double rating = 3.5, int checkIns = 0, int saves = 0,
        int posts = 0, int followees = 0) =>
        new(Guid.NewGuid(), tags, category, km, rating, checkIns, saves, posts, followees);

    private static readonly UserTaste Taste = new([1, 9], [5], FolloweeCount: 4); // beach, viewpoint + likes nature

    [Fact]
    public void Components_follow_the_formula()
    {
        var p = Place([1, 2], 5, 10, rating: 4.0, checkIns: 3, saves: 1, posts: 0, followees: 1);
        var s = PlaceRecommender.Rank([p], Taste, new RecommendationWeights(), 1).Single();
        // place {t1,t2,c5}, user {t1,t9,c5}: intersection 2, union 4
        s.Components.S1Interest.Should().Be(0.5);
        s.Components.S2Distance.Should().Be(0.5);          // 1 / (1 + 10/10)
        s.Components.S3Quality.Should().Be(0.8);           // 4.0 / 5
        s.Components.S4Popularity.Should().Be(1);          // only candidate = max
        s.Components.S5Social.Should().Be(0.25);           // 1 of 4 followees
        s.Components.S6Season.Should().Be(0);              // not in season
        s.Contributions.S2Distance.Should().BeApproximately(0.25 * 0.5 / 1.10, 1e-12);
        var parts = s.Contributions;
        Math.Round(parts.S1Interest + parts.S2Distance + parts.S3Quality + parts.S4Popularity + parts.S5Social + parts.S6Season, 4)
            .Should().Be(s.Score);
        // default weights sum to 1.10 with S6 (P2) and are normalised
        s.Score.Should().BeApproximately((0.35 * 0.5 + 0.25 * 0.5 + 0.20 * 0.8 + 0.10 * 1 + 0.10 * 0.25) / 1.10, 1e-4);
    }

    [Fact]
    public void A_place_in_season_gets_S6_and_moves_up()
    {
        var same = Place([1], 5, 5, rating: 4.0);
        var inSeason = Place([1], 5, 5, rating: 4.0) with { InSeason = true };
        var ranked = PlaceRecommender.Rank([same, inSeason], Taste, new RecommendationWeights(), 2);
        ranked[0].PlaceId.Should().Be(inSeason.PlaceId);
        ranked[0].Components.S6Season.Should().Be(1);
        (ranked[0].Score - ranked[1].Score).Should().BeApproximately(0.10 / 1.10, 1e-4);
    }

    [Fact]
    public void Distance_score_is_one_over_one_plus_km_over_ten()
    {
        PlaceRecommender.DistanceScore(0).Should().Be(1);
        PlaceRecommender.DistanceScore(30).Should().Be(0.25);
    }

    [Fact]
    public void Popularity_is_log_scaled_against_the_best_candidate()
    {
        var popular = Place([], 1, null, checkIns: 99);
        var quiet = Place([], 1, null, checkIns: 9);
        var ranked = PlaceRecommender.Rank([popular, quiet], Taste, new RecommendationWeights(), 2);
        ranked.Single(r => r.PlaceId == popular.PlaceId).Components.S4Popularity.Should().Be(1);
        ranked.Single(r => r.PlaceId == quiet.PlaceId).Components.S4Popularity.Should().BeApproximately(Math.Log(10) / Math.Log(100), 1e-4);
    }

    [Fact]
    public void Without_a_position_distance_is_neutral_and_without_followees_social_is_zero()
    {
        var s = PlaceRecommender.Rank([Place([1], 5, null, followees: 2)], new UserTaste([1], [], 0), new RecommendationWeights(), 1).Single();
        s.Components.S2Distance.Should().Be(PlaceRecommender.NeutralDistanceScore);
        s.Components.S5Social.Should().Be(0);
    }

    [Fact]
    public void Matching_interests_beats_a_slightly_better_rating()
    {
        var match = Place([1, 9], 5, 5, rating: 4.0);
        var other = Place([3], 2, 5, rating: 4.3);
        PlaceRecommender.Rank([other, match], Taste, new RecommendationWeights(), 2).First().PlaceId.Should().Be(match.PlaceId);
    }

    [Fact]
    public void Weights_come_from_config_and_are_normalised()
    {
        var p = Place([1], 5, 0, rating: 5);
        var onlyDistance = new RecommendationWeights { Interest = 0, Distance = 2, Quality = 0, Popularity = 0, Social = 0, Season = 0 };
        PlaceRecommender.Rank([p], Taste, onlyDistance, 1).Single().Score.Should().Be(1);
    }

    [Fact]
    public void Favourite_categories_need_two_visits_or_saves()
    {
        PlaceRecommender.FavouriteCategories([3, 3, 5, 2, 2, 2, 7, 7, 1, 1]).Should().Equal(2, 1, 3);
        PlaceRecommender.FavouriteCategories([4]).Should().BeEmpty();
    }

    [Fact]
    public void Equal_numeric_tag_and_category_ids_remain_distinct()
    {
        var candidate = Place([], 7, null);
        var ranked = PlaceRecommender.Rank([candidate], new UserTaste([7, 7], [], 0), new(), 1);
        ranked.Single().Components.S1Interest.Should().Be(0);
        ranked.Single().Components.S4Popularity.Should().Be(0);
    }

    [Fact]
    public void Zero_weight_sum_uses_defaults_and_empty_pool_stays_empty()
    {
        var zero = new RecommendationWeights { Interest = 0, Distance = 0, Quality = 0, Popularity = 0, Social = 0, Season = 0 };
        var candidate = Place([], 1, null);
        PlaceRecommender.Rank([], Taste, zero, 10).Should().BeEmpty();
        PlaceRecommender.Rank([candidate], Taste, zero, 1)
            .Should().Equal(PlaceRecommender.Rank([candidate], Taste, new(), 1));
    }

    [Fact]
    public void Pool_maximum_changes_popularity_without_changing_the_place()
    {
        var target = Place([10], 3, 1.0724, rating: 4.1755, checkIns: 26, posts: 8);
        var taste = new UserTaste([1, 5, 8], [3], 1);
        double Score(int maximum) => PlaceRecommender.Rank([target, Place([], 2, null, checkIns: maximum)], taste, new(), 2)
            .Single(x => x.PlaceId == target.PlaceId).Score;
        Score(103).Should().Be(0.4903);
        Score(66).Should().Be(0.4976);
    }
}

/// <summary>AI02 post-check.</summary>
public class ItineraryJsonParserTests
{
    private static readonly IReadOnlySet<string> Codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "p1", "p2", "p3", "p4" };

    [Fact]
    public void Valid_answer_with_markdown_fence_and_text_around_it()
    {
        var text = "Đây là lịch trình:\n```json\n{\"days\":[{\"day\":1,\"items\":[{\"placeId\":\"p2\",\"time\":\"08:30\",\"note\":\"Ngắm bình minh\"}," +
                   "{\"placeId\":\"p1\",\"time\":\"10:00\"}]}],\"summary\":\"Một ngày nhẹ nhàng.\"}\n```";
        var r = ItineraryJsonParser.Parse(text, Codes, 1);
        r.Success.Should().BeTrue();
        r.Days.Single().Items.Select(i => i.PlaceCode).Should().Equal("p2", "p1");
        r.Days[0].Items[0].Time.Should().Be(new TimeOnly(8, 30));
        r.Days[0].Items[0].Note.Should().Be("Ngắm bình minh");
        r.Summary.Should().Be("Một ngày nhẹ nhàng.");
    }

    [Fact]
    public void A_valid_but_too_short_plan_is_asked_again()
    {
        // The model copied the one-item example: valid JSON, but 1 place for a 2-day trip of 3 places a day.
        var shortPlan = ItineraryJsonParser.Parse("{\"days\":[{\"day\":1,\"items\":[{\"placeId\":\"p1\"}]}],\"summary\":\"\"}", Codes, 2);
        shortPlan.Success.Should().BeTrue();
        var reason = ItineraryDraftService.MissingPlaces(shortPlan, days: 2, perDay: 3);
        reason.Should().Contain("ngày 1: 1").And.Contain("ngày 2: 0");

        // One place less than asked is tolerated.
        var fine = ItineraryJsonParser.Parse("{\"days\":[{\"day\":1,\"items\":[{\"placeId\":\"p1\"},{\"placeId\":\"p2\"}]}," +
                                             "{\"day\":2,\"items\":[{\"placeId\":\"p3\"},{\"placeId\":\"p4\"}]}]}", Codes, 2);
        ItineraryDraftService.MissingPlaces(fine, days: 2, perDay: 3).Should().BeNull();
    }

    [Fact]
    public void Unknown_ids_duplicates_and_extra_days_are_removed()
    {
        var text = "{\"days\":[{\"day\":1,\"items\":[{\"placeId\":\"p1\"},{\"placeId\":\"p99\"},{\"placeId\":\"Chợ Đà Lạt\"}]}," +
                   "{\"day\":2,\"items\":[{\"placeId\":\"P1\"},{\"placeId\":\"p3\",\"time\":\"25:00\"}]}," +
                   "{\"day\":3,\"items\":[{\"placeId\":\"p4\"}]}]}";
        var r = ItineraryJsonParser.Parse(text, Codes, 2);
        r.Success.Should().BeTrue();
        r.Days.Should().HaveCount(2);
        r.Days[0].Items.Select(i => i.PlaceCode).Should().Equal("p1");
        r.Days[1].Items.Select(i => i.PlaceCode).Should().Equal("p3");
        r.Days[1].Items[0].Time.Should().BeNull("25:00 is not a time");
        r.Removed.Should().Be(4); // p99, the invented name, duplicate P1, day 3
        r.Returned.Should().Be(6); // all 6 items returned by the model (including day 3) so Removed <= Returned
    }

    [Theory]
    [InlineData("")]
    [InlineData("Xin lỗi, tôi không thể giúp.")]
    [InlineData("{\"days\": [ {\"day\": 1, \"items\": [ {\"placeId\": \"p1\" ] } ] }")]
    [InlineData("{\"plan\":[]}")]
    [InlineData("{\"days\":[{\"day\":1,\"items\":[{\"placeId\":\"x\"}]}]}")]
    public void Invalid_answers_fail_with_a_message_for_the_retry_prompt(string text)
    {
        var r = ItineraryJsonParser.Parse(text, Codes, 2);
        r.Success.Should().BeFalse();
        r.Error.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void Prompt_templates_are_files_and_have_no_personal_data_placeholders()
    {
        var store = new FilePromptStore();
        var system = store.Get("itinerary-system");
        var user = store.Get("itinerary-user");
        store.Get("itinerary-retry").Should().Contain("{{error}}");
        system.Should().Contain("JSON").And.Contain("placeId");
        user.Should().Contain("{{places}}").And.Contain("{{province}}").And.Contain("{{interests}}");
        (system + user).Should().NotContainAny("{{name}}", "{{email}}", "{{phone}}");
        PromptTemplate.Fill("Ngày {{days}} ở {{province}}", new Dictionary<string, string> { ["days"] = "2", ["province"] = "Huế" })
            .Should().Be("Ngày 2 ở Huế");
    }
}
