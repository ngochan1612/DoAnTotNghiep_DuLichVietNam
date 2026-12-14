using FluentAssertions;
using TourV.Application.Places;
using TourV.Domain.Prices;

namespace TourV.UnitTests.Prices;

/// <summary>PR: proof (GPS ≤ 300 m or receipt), ≥ 5 reports, median and P10-P90, 1.5× warning, 3× moderation.</summary>
public class PriceRulesTests
{
    [Fact]
    public void A_report_needs_a_close_position_or_a_receipt()
    {
        PriceRules.HasProof(null, hasReceipt: false).Should().BeFalse();
        PriceRules.HasProof(120, false).Should().BeTrue();
        PriceRules.HasProof(300, false).Should().BeTrue("300 m exactly is allowed");
        PriceRules.HasProof(300.5, false).Should().BeFalse();
        PriceRules.HasProof(null, hasReceipt: true).Should().BeTrue();
        PriceRules.HasProof(5_000, hasReceipt: true).Should().BeTrue("a receipt is enough even far away");
    }

    [Fact]
    public void Statistics_need_at_least_five_prices()
    {
        PriceStatistics.Compute([]).Should().BeNull();
        PriceStatistics.Compute([10_000, 20_000, 30_000, 40_000]).Should().BeNull();
        PriceStatistics.Compute([10_000, 20_000, 30_000, 40_000, 50_000]).Should().NotBeNull();
    }

    [Fact]
    public void Median_and_p10_p90_use_linear_interpolation_whatever_the_order()
    {
        var s = PriceStatistics.Compute([50_000, 10_000, 40_000, 20_000, 30_000])!;
        s.Count.Should().Be(5);
        s.Median.Should().Be(30_000);
        s.P10.Should().BeApproximately(14_000, 0.001); // rank 0.4 between 10k and 20k
        s.P90.Should().BeApproximately(46_000, 0.001); // rank 3.6 between 40k and 50k

        var even = PriceStatistics.Compute([10_000, 20_000, 30_000, 40_000, 50_000, 60_000])!;
        even.Median.Should().Be(35_000);
    }

    [Fact]
    public void The_median_ignores_one_extreme_price_unlike_the_mean()
    {
        long[] prices = [30_000, 32_000, 35_000, 35_000, 38_000, 2_000_000];
        var s = PriceStatistics.Compute(prices)!;
        s.Median.Should().Be(35_000);
        prices.Average().Should().BeGreaterThan(300_000, "the mean would be misleading");
    }

    [Fact]
    public void Percentile_of_a_single_value_is_that_value()
    {
        PriceStatistics.Percentile([42], 0.1).Should().Be(42);
        PriceStatistics.Percentile([42], 0.9).Should().Be(42);
        var act = () => PriceStatistics.Percentile([], 0.5);
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Above_one_and_a_half_times_the_median_is_unusual()
    {
        PriceRules.IsUnusual(150_000, 100_000).Should().BeFalse("1.5 × exactly is not above");
        PriceRules.IsUnusual(150_001, 100_000).Should().BeTrue();
        PriceRules.IsUnusual(1_000_000, null).Should().BeFalse("no median: not enough data to warn");
    }

    [Fact]
    public void Deviating_more_than_three_times_goes_to_moderation()
    {
        PriceRules.NeedsModeration(300_000, 100_000).Should().BeFalse();
        PriceRules.NeedsModeration(300_001, 100_000).Should().BeTrue();
        PriceRules.NeedsModeration(34_000, 100_000).Should().BeFalse();
        PriceRules.NeedsModeration(33_000, 100_000).Should().BeTrue("far below the median is suspicious too");
        PriceRules.NeedsModeration(10_000_000, null).Should().BeFalse();
    }

    [Fact]
    public void The_window_is_the_last_six_months()
    {
        PriceRules.WindowStart(new DateOnly(2026, 11, 25)).Should().Be(new DateOnly(2026, 5, 25));
        PriceRules.WindowStart(new DateOnly(2026, 8, 31)).Should().Be(new DateOnly(2026, 2, 28));
    }
}

/// <summary>TI: per month and per day of week × slot, only with ≥ 20 check-ins.</summary>
public class IdealTimeTests
{
    private static IEnumerable<DateTime> Days(int year, int month, DayOfWeek day) =>
        Enumerable.Range(1, DateTime.DaysInMonth(year, month)).Select(d => new DateTime(year, month, d)).Where(d => d.DayOfWeek == day);

    [Theory]
    [InlineData(5, 0)]
    [InlineData(10, 0)]
    [InlineData(11, 1)]
    [InlineData(13, 1)]
    [InlineData(14, 2)]
    [InlineData(17, 2)]
    [InlineData(18, 3)]
    [InlineData(21, 3)]
    [InlineData(22, 4)]
    [InlineData(0, 4)]
    [InlineData(4, 4)]
    public void Hours_fall_into_five_slots(int hour, int slot) => DaySlots.Of(hour).Should().Be(slot);

    [Fact]
    public void Fewer_than_twenty_check_ins_is_not_enough_data()
    {
        var checkIns = Enumerable.Range(0, 19).Select(i => new DateTime(2026, 3, 1).AddDays(i).AddHours(9)).ToList();
        var r = IdealTimeCalculator.Compute(checkIns, [(3, 5)]);
        r.EnoughData.Should().BeFalse();
        r.TotalCheckIns.Should().Be(19);
        r.MinCheckIns.Should().Be(20);
        r.ByMonth.Should().BeEmpty();
        r.BestMonths.Should().BeEmpty();
        r.BusiestSlot.Should().BeNull();
    }

    [Fact]
    public void Counts_months_weekdays_and_slots()
    {
        // 12 on Saturday mornings in March, 8 on Sunday evenings in July
        var saturdays = Days(2026, 3, DayOfWeek.Saturday).Take(4)
            .SelectMany(d => new[] { d.AddHours(8), d.AddHours(9), d.AddHours(10) });
        var sundays = Days(2026, 7, DayOfWeek.Sunday).Take(4).SelectMany(d => new[] { d.AddHours(19), d.AddHours(20) });
        var checkIns = saturdays.Concat(sundays).ToList();
        checkIns.Should().HaveCount(20);

        var r = IdealTimeCalculator.Compute(checkIns, [(3, 5), (3, 4), (7, 2)]);

        r.EnoughData.Should().BeTrue();
        r.ByMonth.Should().HaveCount(12);
        r.ByMonth[2].Should().Be(new MonthStat(3, 12, 4.5));
        r.ByMonth[6].Should().Be(new MonthStat(7, 8, 2));
        r.ByMonth[0].Should().Be(new MonthStat(1, 0, null));
        r.BestMonths.Should().Equal(3, 7);

        r.ByWeekday.Should().HaveCount(7);
        r.ByWeekday[5].DayOfWeek.Should().Be(6, "1 = Monday ... 7 = Sunday");
        r.ByWeekday[5].Counts.Should().Equal(12, 0, 0, 0, 0);
        r.ByWeekday[6].Counts.Should().Equal(0, 0, 0, 8, 0);
        r.BusiestDayOfWeek.Should().Be(6);
        r.BusiestSlot.Should().Be(0);
        r.QuietestDayOfWeek.Should().Be(1, "ties go to the first day of the week");
        r.SlotNames[r.BusiestSlot!.Value].Should().Be("Sáng");
    }

    [Fact]
    public void Ratings_break_ties_between_equally_visited_months()
    {
        var checkIns = Enumerable.Range(1, 10).Select(d => new DateTime(2026, 1, d, 9, 0, 0))
            .Concat(Enumerable.Range(1, 10).Select(d => new DateTime(2026, 2, d, 9, 0, 0))).ToList();
        var r = IdealTimeCalculator.Compute(checkIns, [(1, 3), (2, 5)]);
        r.BestMonths.Should().Equal(2, 1);
    }
}
