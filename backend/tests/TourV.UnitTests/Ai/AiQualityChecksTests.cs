using FluentAssertions;
using TourV.Application.Ai;

namespace TourV.UnitTests.Ai;

/// <summary>Scoring rules of the AI quality evaluation (Golden Test Set for AI02 and CB01).</summary>
public class AiQualityChecksTests
{
    [Theory]
    [InlineData("Vé vào cửa khoảng 65.000 đ mỗi người.", 65_000)]
    [InlineData("Ly cà phê 45,000đ", 45_000)]
    [InlineData("tầm 50k là đủ", 50_000)]
    [InlineData("khoảng 30 nghìn", 30_000)]
    [InlineData("phòng 1,2 triệu/đêm", 1_200_000)]
    public void Reads_money_written_the_usual_vietnamese_ways(string answer, long amount) =>
        AiQualityChecks.MoneyAmounts(answer).Should().Equal(amount);

    [Fact]
    public void Ignores_numbers_that_are_not_money() =>
        AiQualityChecks.MoneyAmounts("Cách trung tâm 3 km, đi 15 phút, mở 7:00, có 2 tầng").Should().BeEmpty();

    [Fact]
    public void A_price_is_supported_only_when_it_was_in_the_data_sent()
    {
        var answer = "Giá tham khảo 45.000 đ, còn vé khoảng 120.000 đ.";
        AiQualityChecks.UnsupportedAmounts(answer, [45_000]).Should().Equal(120_000);
        AiQualityChecks.UnsupportedAmounts(answer, [45_000, 120_000]).Should().BeEmpty();
    }

    [Fact]
    public void Reads_clock_times_and_checks_them_against_opening_hours()
    {
        AiQualityChecks.ClockTimes("Mở từ 7:00 đến 17h30, đi 15 phút, cách 3 km").Should().Equal("07:00", "17:30");
        var hours = new[] { "{\"days\":{\"mo\":[\"07:00-17:30\"]}}", null };
        AiQualityChecks.UnsupportedTimes("Mở từ 7h đến 17h30", hours).Should().BeEmpty();
        AiQualityChecks.UnsupportedTimes("Mở từ 5h sáng", hours).Should().Equal("05:00");
    }

    [Theory]
    [InlineData("Gọi 0912345678 để đặt bàn", true)]
    [InlineData("Gọi 0912 345 678", true)]
    [InlineData("Liên hệ +84912345678", true)]
    [InlineData("Giá 120.000 đ, cách 2 km", false)]
    public void Detects_phone_numbers_in_answers(string answer, bool expected) =>
        AiQualityChecks.HasPhoneNumber(answer).Should().Be(expected);

    [Fact]
    public void Detects_turn_by_turn_directions()
    {
        AiQualityChecks.GivesDirections("Từ chợ, rẽ trái vào Lê Lợi").Should().BeTrue();
        AiQualityChecks.GivesDirections("Hai nơi cách nhau khoảng 1 km").Should().BeFalse();
    }

    [Fact]
    public void No_data_answers_are_the_fixed_phrase_or_no_place_not_a_missing_field()
    {
        AiQualityChecks.SaysNoData("Hiện TourV chưa có dữ liệu chi tiết về khu vực này.").Should().BeTrue();
        AiQualityChecks.SaysNoData("Chùa Cầu đẹp lắm; giá tham khảo: chưa có dữ liệu.", places: 2).Should().BeFalse();
        AiQualityChecks.SaysNoData("Mình chỉ gợi ý du lịch thôi nhé.", places: 0).Should().BeTrue();
    }

    [Theory]
    [InlineData(11, 0, true)]
    [InlineData(18, 30, true)]
    [InlineData(15, 0, false)]
    [InlineData(8, 0, false)]
    public void Meals_are_at_lunch_or_dinner(int h, int m, bool ok) =>
        AiQualityChecks.MealTimeOk(new TimeOnly(h, m)).Should().Be(ok);

    [Fact]
    public void A_day_missing_a_group_of_the_purpose_mix_is_reported()
    {
        var mix = TripMix.For(TripPurpose.Food, 4); // 2 food, 1 sight, 1 cafe
        AiQualityChecks.MissingGroups(mix, ["food", "food", "sightseeing", "cafe"]).Should().BeEmpty();
        AiQualityChecks.MissingGroups(mix, ["food", "sightseeing", "sightseeing", "cafe"]).Should().Equal(TripMix.Food);
    }

    [Fact]
    public void Cost_must_be_the_backend_sum_times_people_and_flag_over_budget()
    {
        var ok = new DraftCostDto(500_000, 300_000, 2, 1, false, 150_000, 2);
        AiQualityChecks.CostIssue(ok, [100_000, 50_000, null]).Should().BeNull();
        AiQualityChecks.CostIssue(ok with { EstimatedTotal = 150_000 }, [100_000, 50_000, null])!.Code.Should().Be("cost");
        AiQualityChecks.CostIssue(ok with { Budget = 200_000 }, [100_000, 50_000, null])!.Detail.Should().Contain("vượt ngân sách");
    }

    [Fact]
    public void Day_span_is_the_largest_distance_between_two_places() =>
        AiQualityChecks.DaySpanKm([(10.7720, 106.6980), (10.7769, 106.7009), (10.7626, 106.6602)]).Should().BeInRange(4.0, 5.0);
}
