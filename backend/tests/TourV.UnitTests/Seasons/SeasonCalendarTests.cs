using FluentAssertions;
using TourV.Domain.Seasons;

namespace TourV.UnitTests.Seasons;

/// <summary>P2 seasons: month ranges that may wrap around the new year, and the current state from visitor reports (MU04).</summary>
public class SeasonCalendarTests
{
    [Theory]
    [InlineData(9, 10, 9, true)]
    [InlineData(9, 10, 11, false)]
    [InlineData(11, 2, 12, true)]
    [InlineData(11, 2, 1, true)]
    [InlineData(11, 2, 3, false)]
    [InlineData(5, 5, 5, true)]
    public void A_season_covers_its_months_even_across_the_new_year(int start, int end, int month, bool expected)
    {
        SeasonCalendar.Covers(start, end, month).Should().Be(expected);
    }

    [Fact]
    public void Months_are_listed_in_order_and_the_wait_is_counted_forward()
    {
        SeasonCalendar.Months(11, 2).Should().Equal(11, 12, 1, 2);
        SeasonCalendar.Months(3, 3).Should().Equal(3);
        SeasonCalendar.MonthsUntilStart(9, 9).Should().Be(0);
        SeasonCalendar.MonthsUntilStart(9, 7).Should().Be(2);
        SeasonCalendar.MonthsUntilStart(1, 11).Should().Be(2, "January comes two months after November");
    }

    [Fact]
    public void Current_state_is_the_most_reported_status_of_the_last_14_days()
    {
        var today = new DateOnly(2026, 10, 10);
        var reports = new (SeasonStatus, DateOnly)[]
        {
            (SeasonStatus.Peak, today), (SeasonStatus.Peak, today.AddDays(-2)), (SeasonStatus.Starting, today.AddDays(-5)),
            (SeasonStatus.NotYet, today.AddDays(-20)), (SeasonStatus.NotYet, today.AddDays(-21)), (SeasonStatus.NotYet, today.AddDays(-22)),
        };
        SeasonCalendar.CurrentStatus(reports, today).Should().Be(SeasonStatus.Peak, "old reports are ignored");
        SeasonCalendar.CurrentStatus([(SeasonStatus.Starting, today.AddDays(-3)), (SeasonStatus.Peak, today)], today)
            .Should().Be(SeasonStatus.Peak, "a tie goes to the most recent report");
        SeasonCalendar.CurrentStatus([(SeasonStatus.Peak, today.AddDays(-14))], today).Should().BeNull();
    }
}
