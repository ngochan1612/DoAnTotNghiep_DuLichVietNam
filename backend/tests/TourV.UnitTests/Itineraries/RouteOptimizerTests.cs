using FluentAssertions;
using TourV.Application.Itineraries;
using TourV.Domain.Places;

namespace TourV.UnitTests.Itineraries;

/// <summary>ST05 route optimisation.</summary>
public class RouteOptimizerTests
{
    private static readonly DateTime Morning = new(2026, 11, 23, 8, 0, 0); // Monday 08:00 (Vietnam time)

    private static RouteStop Stop(string name, double lat, double lng, string? hours = null, int stay = 60)
    {
        WeeklyOpeningHours? h = null;
        if (hours is not null) OpeningHoursParser.TryParse(hours, out h);
        return new RouteStop(Guid.NewGuid(), name, lat, lng, stay, h);
    }

    /// <summary>Points along a line (about 1.1 km apart per 0.01° of latitude).</summary>
    private static RouteStop[] Line(params int[] positions) =>
        positions.Select(p => Stop($"P{p}", 10.70 + p * 0.01, 106.70)).ToArray();

    [Fact]
    public void Distance_uses_haversine_times_road_factor()
    {
        var straight = TourV.Domain.Common.Geo.HaversineMeters(10.70, 106.70, 10.80, 106.70) / 1000;
        RouteOptimizer.RoadKm(10.70, 106.70, 10.80, 106.70).Should().BeApproximately(straight * 1.3, 1e-6);
    }

    [Fact]
    public void Zigzag_order_is_straightened()
    {
        var stops = Line(0, 3, 1, 4, 2); // user typed them in a bad order
        var r = RouteOptimizer.Optimize(new RouteRequest(stops, Morning));
        r.Method.Should().Be("brute-force");
        string.Join(",", r.Order.Select(id => stops.First(s => s.Id == id).Name)).Should().BeOneOf("P0,P1,P2,P3,P4", "P4,P3,P2,P1,P0");
        r.KmAfter.Should().BeLessThan(r.KmBefore);
        r.KmSaved.Should().BeGreaterThan(0);
        r.Warnings.Should().BeEmpty();
    }

    [Fact]
    public void Start_point_decides_the_direction()
    {
        var stops = Line(0, 1, 2, 3);
        // start next to P3: visit P3, P2, P1, P0
        var r = RouteOptimizer.Optimize(new RouteRequest(stops, Morning, 10.73 + 0.001, 106.70));
        r.Order.Select(id => stops.First(s => s.Id == id).Name).Should().Equal("P3", "P2", "P1", "P0");
    }

    [Fact]
    public void Already_optimal_order_is_kept()
    {
        var stops = Line(0, 1, 2);
        var r = RouteOptimizer.Optimize(new RouteRequest(stops, Morning));
        r.Order.Should().Equal(stops.Select(s => s.Id));
        r.KmAfter.Should().Be(r.KmBefore);
    }

    [Fact]
    public void Schedule_uses_25_kmh_and_the_stay_time()
    {
        var stops = new[] { Stop("A", 10.70, 106.70, stay: 30), Stop("B", 10.80, 106.70, stay: 45) };
        var r = RouteOptimizer.Optimize(new RouteRequest(stops, Morning));
        var first = r.Schedule[0];
        var second = r.Schedule[1];
        first.Arrival.Should().Be(Morning);
        first.Departure.Should().Be(Morning.AddMinutes(30));
        var travelMinutes = second.TravelKm / 25 * 60;
        (second.Arrival - first.Departure).TotalMinutes.Should().BeApproximately(travelMinutes, 1);
        (second.Departure - second.Arrival).TotalMinutes.Should().Be(45);
    }

    [Fact]
    public void Opening_hours_beat_distance()
    {
        // Museum M closes at 10:00; bar Q only opens at 18:00 is not needed. M is the far end of the line.
        var a = Stop("A", 10.70, 106.70);
        var b = Stop("B", 10.71, 106.70);
        var m = Stop("M", 10.72, 106.70, "Mo-Su 08:00-10:00");
        // Shortest path from no fixed start: A, B, M (M reached at ~10:05 -> violation) or M, B, A (fine).
        var r = RouteOptimizer.Optimize(new RouteRequest([a, b, m], Morning));
        r.Order.First().Should().Be(m.Id);
        r.Warnings.Should().BeEmpty();
        r.Schedule.Should().OnlyContain(s => s.OpeningHoursOk);
    }

    [Fact]
    public void Arriving_early_means_waiting_for_opening()
    {
        var market = Stop("Chợ đêm", 10.70, 106.70, "Mo-Su 17:00-23:00");
        var r = RouteOptimizer.Optimize(new RouteRequest([market], Morning));
        r.Schedule[0].Arrival.Should().Be(Morning.Date.AddHours(17));
        r.Schedule[0].WaitMinutes.Should().Be(9 * 60);
        r.Warnings.Should().BeEmpty();
    }

    [Fact]
    public void Impossible_plan_returns_best_order_with_warnings()
    {
        var closedMonday = Stop("Bảo tàng", 10.70, 106.70, "Mo off; Tu-Su 08:00-17:00");
        var r = RouteOptimizer.Optimize(new RouteRequest([closedMonday, Stop("Công viên", 10.71, 106.70)], Morning));
        r.Order.Should().HaveCount(2);
        r.Warnings.Should().ContainSingle().Which.Should().StartWith("Bảo tàng");
    }

    [Fact]
    public void More_than_8_stops_uses_nearest_neighbour_and_2_opt()
    {
        var order = new[] { 0, 9, 1, 8, 2, 7, 3, 6, 4, 5, 10, 11 };
        var stops = Line(order);
        var r = RouteOptimizer.Optimize(new RouteRequest(stops, Morning));
        r.Method.Should().Be("nearest-neighbour+2-opt");
        var names = r.Order.Select(id => stops.First(s => s.Id == id).Name).ToList();
        string.Join(",", names).Should().BeOneOf(
            string.Join(",", Enumerable.Range(0, 12).Select(i => $"P{i}")),
            string.Join(",", Enumerable.Range(0, 12).Reverse().Select(i => $"P{i}")));
        r.KmAfter.Should().BeLessThan(r.KmBefore / 3);
    }

    [Fact]
    public void Empty_day()
    {
        var r = RouteOptimizer.Optimize(new RouteRequest([], Morning));
        r.Order.Should().BeEmpty();
        r.KmSaved.Should().Be(0);
    }
}
