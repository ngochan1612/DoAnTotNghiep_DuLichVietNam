using FluentAssertions;
using TourV.Application.Journal;
using TourV.Domain.Journal;

namespace TourV.UnitTests.Journal;

/// <summary>Business rules ST02: within 300 m, once per place per day in Vietnam time.</summary>
public class CheckInRulesTests
{
    [Fact]
    public void Within_300_metres_is_accepted()
    {
        // ~200 m north of Chợ Bến Thành
        var d = CheckInRules.Distance(10.7725, 106.6980, 10.7743, 106.6980);
        d.Should().BeInRange(190, 210);
        CheckInRules.Validate(d, alreadyCheckedInToday: false).Should().Be(CheckInError.None);
    }

    [Fact]
    public void More_than_300_metres_is_refused()
    {
        var d = CheckInRules.Distance(10.7725, 106.6980, 10.7755, 106.6980); // ~334 m
        d.Should().BeGreaterThan(300);
        CheckInRules.Validate(d, false).Should().Be(CheckInError.TooFar);
        CheckInRules.Validate(300, false).Should().Be(CheckInError.None, "300 m exactly is allowed");
    }

    [Fact]
    public void Second_check_in_the_same_day_is_refused()
    {
        CheckInRules.Validate(10, alreadyCheckedInToday: true).Should().Be(CheckInError.AlreadyToday);
    }

    [Fact]
    public void The_day_is_counted_in_vietnam_time()
    {
        // 23:30 UTC on 21 Nov is 06:30 on 22 Nov in Vietnam
        CheckInRules.LocalDate(new DateTime(2026, 11, 21, 23, 30, 0, DateTimeKind.Utc)).Should().Be(new DateOnly(2026, 11, 22));
        // 16:59 UTC is still 23:59 the same day in Vietnam
        CheckInRules.LocalDate(new DateTime(2026, 11, 21, 16, 59, 0, DateTimeKind.Utc)).Should().Be(new DateOnly(2026, 11, 21));
    }
}

/// <summary>ST04 monthly/yearly statistics come only from check-ins.</summary>
public class JourneyStatsTests
{
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid(), C = Guid.NewGuid();

    private static readonly CheckInRow[] Rows =
    [
        new(new DateOnly(2025, 12, 30), A, 68, "Lâm Đồng", "Thiên nhiên"),
        new(new DateOnly(2026, 1, 5), A, 68, "Lâm Đồng", "Thiên nhiên"),
        new(new DateOnly(2026, 1, 6), B, 68, "Lâm Đồng", "Cà phê"),
        new(new DateOnly(2026, 3, 1), C, 79, "TP. Hồ Chí Minh", "Ẩm thực"),
        new(new DateOnly(2026, 3, 2), C, 79, "TP. Hồ Chí Minh", "Ẩm thực"),
    ];

    [Fact]
    public void Year_view()
    {
        var s = JourneyStatsCalculator.Compute(Rows, 2026, null);
        s.CheckIns.Should().Be(4);
        s.Places.Should().Be(3);
        s.Provinces.Should().Be(2);
        s.NewPlaces.Should().Be(2, "place A was first visited in 2025");
        s.Counts.Should().HaveCount(12);
        s.Counts[0].Should().Be(2);
        s.Counts[2].Should().Be(2);
        s.ByCategory.First().Should().Be(new CountDto("Ẩm thực", 2));
        s.TopProvinces.Select(p => p.Name).Should().Contain(["Lâm Đồng", "TP. Hồ Chí Minh"]);
        s.AllTimePlaces.Should().Be(3);
        s.AllTimeProvinces.Should().Be(2);
    }

    [Fact]
    public void Month_view_has_one_count_per_day()
    {
        var s = JourneyStatsCalculator.Compute(Rows, 2026, 3);
        s.Counts.Should().HaveCount(31);
        s.Counts[0].Should().Be(1);
        s.Counts[1].Should().Be(1);
        s.CheckIns.Should().Be(2);
        s.NewPlaces.Should().Be(1);
    }

    [Fact]
    public void Empty_period()
    {
        var s = JourneyStatsCalculator.Compute(Rows, 2024, 2);
        s.CheckIns.Should().Be(0);
        s.Counts.Should().HaveCount(29).And.OnlyContain(c => c == 0);
    }
}
