using FluentAssertions;
using TourV.Application.Common;
using TourV.Application.Places;
using TourV.Domain.Common;
using TourV.Domain.Places;
using TourV.UnitTests.Users;

namespace TourV.UnitTests.Places;

/// <summary>Business rule: displayed score = (v·R + m·C) / (v + m), m = 5.</summary>
public class BayesianRatingTests
{
    [Fact]
    public void A_place_without_reviews_shows_the_system_mean()
    {
        BayesianRating.Score(votes: 0, average: 0, globalMean: 3.8).Should().Be(3.8);
    }

    [Fact]
    public void Few_reviews_are_pulled_toward_the_system_mean()
    {
        // 1 review of 5 stars, system mean 3.5: (1*5 + 5*3.5) / 6 = 3.75
        BayesianRating.Score(1, 5, 3.5).Should().BeApproximately(3.75, 1e-9);
    }

    [Fact]
    public void Many_reviews_converge_to_the_place_average()
    {
        BayesianRating.Score(1000, 4.6, 3.5).Should().BeApproximately(4.6, 0.01);
    }

    [Fact]
    public void Uses_m_equal_5_by_default()
    {
        BayesianRating.DefaultMinimumVotes.Should().Be(5);
        BayesianRating.Score(5, 4, 3).Should().BeApproximately(3.5, 1e-9);
    }

    [Fact]
    public void A_place_with_more_good_reviews_ranks_above_a_single_perfect_review()
    {
        var single = BayesianRating.Score(1, 5, 3.5);
        var many = BayesianRating.Score(40, 4.5, 3.5);
        many.Should().BeGreaterThan(single);
    }

    [Fact]
    public void Displayed_score_is_rounded_to_one_decimal()
    {
        PlaceMapping.Score(3, 4.666, 3.5).Should().Be(3.9); // (3*4.666 + 17.5) / 8 = 3.937
    }
}

public class TextNormalizerTests
{
    [Theory]
    [InlineData("Chợ Bến Thành", "cho ben thanh")]
    [InlineData("  ĐÀ   LẠT ", "da lat")]
    [InlineData("Phố cổ Hội An", "pho co hoi an")]
    [InlineData("Nhà thờ Đức Bà", "nha tho duc ba")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Search_key_has_no_diacritics_and_is_lower_case(string? input, string expected)
    {
        TextNormalizer.ForSearch(input).Should().Be(expected);
    }

    [Theory]
    [InlineData("TP. Hồ Chí Minh", "ho chi minh")]
    [InlineData("Thanh Hóa", "thanh hoa")]
    [InlineData("Đắk Lắk", "dak lak")]
    [InlineData("Huế", "hue")]
    public void Province_names_are_searched_without_their_prefix_and_accents(string name, string key)
    {
        PlaceKeyword.ProvinceKey(name).Should().Be(key);
    }

    [Theory]
    [InlineData("ha giang", 8)]
    [InlineData("hoa binh", 25)]
    [InlineData("binh duong", 79)]
    [InlineData("dak nong", 68)]
    public void A_former_province_name_leads_to_the_province_it_was_merged_into(string key, int provinceId)
    {
        FormerProvinces.Find(key)!.Value.ProvinceId.Should().Be(provinceId);
        FormerProvinces.Find("ha").Should().BeNull("only the whole name counts");
    }

    [Fact]
    public void Query_without_accents_matches_the_name()
    {
        TextNormalizer.ForSearch("Bảo tàng Chứng tích Chiến tranh").Should().Contain(TextNormalizer.ForSearch("chung tich"));
    }
}

public class OpeningHoursTests
{
    private static WeeklyOpeningHours Parse(string text)
    {
        OpeningHoursParser.TryParse(text, out var hours).Should().BeTrue(text);
        return hours!;
    }

    [Fact]
    public void Every_day_same_hours()
    {
        var h = Parse("Mo-Su 07:00-17:30");
        h.IsOpenAt(DayOfWeek.Wednesday, new TimeOnly(7, 0)).Should().BeTrue();
        h.IsOpenAt(DayOfWeek.Sunday, new TimeOnly(17, 29)).Should().BeTrue();
        h.IsOpenAt(DayOfWeek.Sunday, new TimeOnly(17, 30)).Should().BeFalse();
        h.IsOpenAt(DayOfWeek.Monday, new TimeOnly(6, 59)).Should().BeFalse();
    }

    [Fact]
    public void Time_without_days_means_every_day()
    {
        var h = Parse("08:00-11:00,14:00-16:00");
        foreach (var d in WeeklyOpeningHours.Week) h.For(d).Should().HaveCount(2);
        h.IsOpenAt(DayOfWeek.Friday, new TimeOnly(12, 0)).Should().BeFalse();
        h.IsOpenAt(DayOfWeek.Friday, new TimeOnly(15, 0)).Should().BeTrue();
    }

    [Fact]
    public void Several_rules_and_closed_days()
    {
        var h = Parse("Mo off; Tu-Su 08:00-12:00,13:30-17:00");
        h.For(DayOfWeek.Monday).Should().BeEmpty();
        h.IsOpenAt(DayOfWeek.Monday, new TimeOnly(9, 0)).Should().BeFalse();
        h.IsOpenAt(DayOfWeek.Tuesday, new TimeOnly(9, 0)).Should().BeTrue();
        h.IsOpenAt(DayOfWeek.Tuesday, new TimeOnly(12, 30)).Should().BeFalse();
    }

    [Fact]
    public void Later_rule_overrides_earlier_one()
    {
        var h = Parse("Mo-Su 08:00-17:00; Sa,Su 07:00-21:00");
        h.IsOpenAt(DayOfWeek.Saturday, new TimeOnly(20, 0)).Should().BeTrue();
        h.IsOpenAt(DayOfWeek.Friday, new TimeOnly(20, 0)).Should().BeFalse();
    }

    [Fact]
    public void Comma_between_rules_and_spaces_in_time_lists()
    {
        var h = Parse("Mo-Fr 07:00-18:00, Sa 08:00-12:00");
        h.IsOpenAt(DayOfWeek.Saturday, new TimeOnly(9, 0)).Should().BeTrue();
        h.For(DayOfWeek.Sunday).Should().BeEmpty();
        Parse("Mo-Su 07:30-12:00, 13:30-17:00").For(DayOfWeek.Monday).Should().HaveCount(2);
    }

    [Fact]
    public void Overnight_ranges_continue_after_midnight()
    {
        var h = Parse("Fr,Sa 18:00-02:00");
        h.IsOpenAt(DayOfWeek.Friday, new TimeOnly(23, 0)).Should().BeTrue();
        h.IsOpenAt(DayOfWeek.Saturday, new TimeOnly(1, 30)).Should().BeTrue();
        h.IsOpenAt(DayOfWeek.Sunday, new TimeOnly(1, 30)).Should().BeTrue();
        h.IsOpenAt(DayOfWeek.Sunday, new TimeOnly(3, 0)).Should().BeFalse();
        h.IsOpenAt(DayOfWeek.Friday, new TimeOnly(1, 0)).Should().BeFalse();
    }

    [Fact]
    public void Until_midnight_and_24_7()
    {
        Parse("Mo-Su 08:00-24:00").IsOpenAt(DayOfWeek.Monday, new TimeOnly(23, 59)).Should().BeTrue();
        Parse("Mo-Su 08:00-24:00").IsOpenAt(DayOfWeek.Tuesday, new TimeOnly(0, 30)).Should().BeFalse();
        var always = Parse("24/7");
        always.AlwaysOpen.Should().BeTrue();
        always.IsOpenAt(DayOfWeek.Sunday, new TimeOnly(3, 0)).Should().BeTrue();
    }

    [Fact]
    public void Wrapping_day_range()
    {
        var h = Parse("Fr-Mo 09:00-17:00");
        h.For(DayOfWeek.Saturday).Should().NotBeEmpty();
        h.For(DayOfWeek.Monday).Should().NotBeEmpty();
        h.For(DayOfWeek.Wednesday).Should().BeEmpty();
    }

    [Fact]
    public void Holiday_only_rules_are_ignored()
    {
        var h = Parse("Mo-Su 08:00-17:00; PH off");
        h.IsOpenAt(DayOfWeek.Monday, new TimeOnly(9, 0)).Should().BeTrue();
    }

    [Theory]
    [InlineData("sunrise-sunset")]
    [InlineData("Mo-Fr 08:00+")]
    [InlineData("Jan-Mar Mo 08:00-17:00")]
    [InlineData("Mo-Fr 25:00-26:00")]
    [InlineData("mở cửa cả ngày")]
    [InlineData("")]
    public void Unsupported_syntax_is_rejected(string text)
    {
        OpeningHoursParser.TryParse(text, out _).Should().BeFalse();
    }

    [Fact]
    public void Json_round_trip_keeps_the_schedule()
    {
        var h = Parse("Mo off; Tu-Su 08:00-12:00,13:30-24:00");
        var back = WeeklyOpeningHours.FromJson(h.ToJson())!;
        foreach (var d in WeeklyOpeningHours.Week) back.For(d).Should().Equal(h.For(d));
        WeeklyOpeningHours.FromJson(Parse("24/7").ToJson())!.AlwaysOpen.Should().BeTrue();
        WeeklyOpeningHours.FromJson("not json").Should().BeNull();
    }

    [Fact]
    public void Visit_must_fit_inside_opening_hours()
    {
        var h = Parse("Mo-Su 08:00-17:00");
        h.IsOpenDuring(new DateTime(2026, 11, 23, 15, 30, 0), TimeSpan.FromMinutes(60)).Should().BeTrue();
        h.IsOpenDuring(new DateTime(2026, 11, 23, 16, 30, 0), TimeSpan.FromMinutes(60)).Should().BeFalse();
    }

    [Fact]
    public void Dto_marks_today_and_open_now_in_vietnam_time()
    {
        // 2026-11-23 is a Monday; 03:00 UTC = 10:00 in Vietnam.
        var vietnamNow = VietnamTime.ToLocal(new DateTime(2026, 11, 23, 3, 0, 0, DateTimeKind.Utc));
        var h = Parse("Mo-Su 08:00-17:00");
        var dto = PlaceMapping.ToDto(h.ToJson(), "Mo-Su 08:00-17:00", vietnamNow)!;
        dto.IsOpenNow.Should().BeTrue();
        dto.Days.Should().HaveCount(7);
        dto.Days.Single(d => d.IsToday).DayOfWeek.Should().Be(1);
        dto.Days[0].Ranges.Should().Equal("08:00-17:00");
    }

    [Fact]
    public void Unparsed_text_is_still_shown()
    {
        var dto = PlaceMapping.ToDto(null, "sunrise-sunset", DateTime.Now)!;
        dto.Text.Should().Be("sunrise-sunset");
        dto.IsOpenNow.Should().BeNull();
        PlaceMapping.ToDto(null, null, DateTime.Now).Should().BeNull();
    }
}

public class GeoAndTimeTests
{
    [Fact]
    public void Haversine_distance_between_two_known_points()
    {
        // Chợ Bến Thành -> Nhà thờ Đức Bà, about 1.1 km
        var d = Geo.HaversineMeters(10.7725, 106.6980, 10.7798, 106.6990);
        d.Should().BeInRange(780, 860);
        Geo.HaversineMeters(21.0285, 105.8542, 10.8231, 106.6297).Should().BeInRange(1_130_000, 1_150_000);
    }

    [Fact]
    public void Vietnam_time_is_utc_plus_7()
    {
        var local = VietnamTime.ToLocal(new DateTime(2026, 11, 22, 18, 30, 0, DateTimeKind.Utc));
        local.Should().Be(new DateTime(2026, 11, 23, 1, 30, 0));
        VietnamTime.Today(new FixedClock(new DateTimeOffset(2026, 11, 22, 18, 30, 0, TimeSpan.Zero)))
            .Should().Be(new DateOnly(2026, 11, 23));
    }
}

public class CursorTests
{
    [Fact]
    public void Cursor_round_trip()
    {
        var c = new Cursor(new DateTime(2026, 11, 22, 1, 2, 3, DateTimeKind.Utc).AddTicks(1234), Guid.CreateVersion7());
        Cursor.Decode(c.Encode()).Should().Be(c);
        Cursor.Decode(null).Should().BeNull();
    }

    [Fact]
    public void Invalid_cursor_is_a_bad_request()
    {
        var act = () => Cursor.Decode("not-a-cursor");
        act.Should().Throw<AppException>().Which.StatusCode.Should().Be(400);
    }
}

public class PlaceValidatorTests
{
    [Fact]
    public void Radius_needs_a_position()
    {
        var v = new PlaceSearchQueryValidator();
        v.Validate(new PlaceSearchQuery { RadiusKm = 10 }).IsValid.Should().BeFalse();
        v.Validate(new PlaceSearchQuery { Lat = 10.77, Lng = 106.7, RadiusKm = 10 }).IsValid.Should().BeTrue();
        v.Validate(new PlaceSearchQuery { Lat = 10.77 }).IsValid.Should().BeFalse();
        v.Validate(new PlaceSearchQuery { Lat = 10.77, Lng = 106.7, RadiusKm = 500 }).IsValid.Should().BeFalse();
        v.Validate(new PlaceSearchQuery { Size = 100 }).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Review_rating_is_between_1_and_5()
    {
        var v = new UpsertReviewRequestValidator();
        v.Validate(new UpsertReviewRequest(0, null)).IsValid.Should().BeFalse();
        v.Validate(new UpsertReviewRequest(6, null)).IsValid.Should().BeFalse();
        v.Validate(new UpsertReviewRequest(5, "Rất đẹp")).IsValid.Should().BeTrue();
        v.Validate(new UpsertReviewRequest(4, new string('a', Review.ContentMaxLength + 1))).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Proposal_needs_name_category_valid_coordinates_and_valid_hours()
    {
        var v = new ProposePlaceRequestValidator();
        var ok = new ProposePlaceRequest("Quán cà phê Mới", 3, 10.77, 106.70, null, null, null, "Mo-Su 07:00-22:00");
        v.Validate(ok).IsValid.Should().BeTrue();
        v.Validate(ok with { Name = " " }).IsValid.Should().BeFalse();
        v.Validate(ok with { CategoryId = 0 }).IsValid.Should().BeFalse();
        v.Validate(ok with { Latitude = 95 }).IsValid.Should().BeFalse();
        v.Validate(ok with { OpeningHoursText = "lúc nào cũng mở" }).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Map_bounds_must_be_a_real_box()
    {
        var v = new PlaceMapQueryValidator();
        v.Validate(new PlaceMapQuery { MinLat = 10, MinLng = 106, MaxLat = 11, MaxLng = 107 }).IsValid.Should().BeTrue();
        v.Validate(new PlaceMapQuery { MinLat = 11, MinLng = 106, MaxLat = 10, MaxLng = 107 }).IsValid.Should().BeFalse();
    }
}
