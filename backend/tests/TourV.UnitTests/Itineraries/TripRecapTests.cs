using FluentAssertions;
using TourV.Application.Itineraries;

namespace TourV.UnitTests.Itineraries;

/// <summary>Trip recap (decided 2026-12-06): status from the dates, numbers from the plan and the traveller's own check-ins.</summary>
public class TripRecapTests
{
    private static readonly DateOnly Start = new(2026, 12, 10);

    [Fact]
    public void Status_follows_the_trip_dates()
    {
        var end = TripRecapCalculator.EndDate(Start, dayCount: 3);
        end.Should().Be(new DateOnly(2026, 12, 12));
        TripRecapCalculator.Status(Start, end, new DateOnly(2026, 12, 9)).Should().Be(TripRecapStatus.NotStarted);
        TripRecapCalculator.Status(Start, end, Start).Should().Be(TripRecapStatus.InProgress);
        TripRecapCalculator.Status(Start, end, end).Should().Be(TripRecapStatus.InProgress);
        TripRecapCalculator.Status(Start, end, end.AddDays(1)).Should().Be(TripRecapStatus.Finished);
        TripRecapCalculator.EndDate(Start, 0).Should().Be(Start, "a plan without days lasts its start day");
    }

    [Fact]
    public void Numbers_count_planned_and_extra_places_distance_days_and_provinces()
    {
        Guid p1 = Guid.NewGuid(), p2 = Guid.NewGuid(), p3 = Guid.NewGuid(), extra = Guid.NewGuid();
        var day1 = new DateTime(2026, 12, 10, 1, 0, 0, DateTimeKind.Utc);
        var checkIns = new List<RecapCheckIn>
        {
            // given out of order: the calculator sorts by time
            new(extra, 10.80, 106.70, 79, day1.AddDays(1), new DateOnly(2026, 12, 11)),
            new(p1, 10.77, 106.70, 79, day1, new DateOnly(2026, 12, 10)),
            new(p2, 10.78, 106.70, 79, day1.AddHours(2), new DateOnly(2026, 12, 10)),
        };
        var n = TripRecapCalculator.Compute([p1, p2, p3], checkIns);
        n.PlannedStops.Should().Be(3);
        n.VisitedPlannedStops.Should().Be(2);
        n.ExtraPlaces.Should().Be(1);
        n.ActiveDays.Should().Be(2);
        n.ProvinceIds.Should().Equal(79);
        // 0.01° + 0.02° of latitude ≈ 3.34 km in a straight line, × 1.3
        n.DistanceKm.Should().BeApproximately(3.34 * 1.3, 0.1);
    }

    [Fact]
    public void No_check_ins_give_zero_distance()
    {
        var n = TripRecapCalculator.Compute([Guid.NewGuid()], []);
        n.DistanceKm.Should().Be(0);
        n.VisitedPlannedStops.Should().Be(0);
        n.ActiveDays.Should().Be(0);
    }
}
