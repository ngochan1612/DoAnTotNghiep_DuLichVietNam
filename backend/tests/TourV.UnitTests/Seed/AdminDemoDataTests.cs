using FluentAssertions;
using TourV.Infrastructure.Seed;

namespace TourV.UnitTests.Seed;

/// <summary>Admin demo data (QT01): every day of the last 6 months reaches the floor, and a second run adds nothing.</summary>
public sealed class AdminDemoDataTests
{
    private static readonly DateOnly Monday = new(2026, 11, 30);

    [Theory]
    [InlineData(6, 6)]
    [InlineData(20, 6)]
    [InlineData(1, 1)]
    public void Day_at_or_above_the_floor_needs_nothing(int existing, int floor) =>
        DemoDataSeeder.MissingForDay(Monday, existing, floor).Should().Be(0);

    [Fact]
    public void Empty_day_is_filled_to_at_least_the_floor_and_at_most_1_6_times_it()
    {
        for (var day = Monday; day < Monday.AddDays(60); day = day.AddDays(1))
        {
            var missing = DemoDataSeeder.MissingForDay(day, 0, DemoDataSeeder.MinCheckInsPerDay);
            missing.Should().BeGreaterThanOrEqualTo(DemoDataSeeder.MinCheckInsPerDay);
            missing.Should().BeLessThanOrEqualTo((int)Math.Round(DemoDataSeeder.MinCheckInsPerDay * 1.5 * 1.6));
        }
    }

    [Fact]
    public void Second_run_adds_nothing()
    {
        for (var day = Monday; day < Monday.AddDays(30); day = day.AddDays(1))
            foreach (var existing in new[] { 0, 2, 5 })
            {
                var added = DemoDataSeeder.MissingForDay(day, existing, DemoDataSeeder.MinCheckInsPerDay);
                DemoDataSeeder.MissingForDay(day, existing + added, DemoDataSeeder.MinCheckInsPerDay).Should().Be(0);
            }
    }

    [Fact]
    public void Same_day_gives_the_same_target_and_weekends_are_busier()
    {
        DemoDataSeeder.MissingForDay(Monday, 0, 6).Should().Be(DemoDataSeeder.MissingForDay(Monday, 0, 6));
        var weekdays = Enumerable.Range(0, 70).Select(i => Monday.AddDays(i))
            .Where(d => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)).Average(d => DemoDataSeeder.MissingForDay(d, 0, 6));
        var weekends = Enumerable.Range(0, 70).Select(i => Monday.AddDays(i))
            .Where(d => d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday).Average(d => DemoDataSeeder.MissingForDay(d, 0, 6));
        weekends.Should().BeGreaterThan(weekdays);
    }
}
