using FluentAssertions;
using TourV.Application.Ai;
using TourV.Application.Itineraries;
using TourV.Domain.Places;

namespace TourV.UnitTests.Ai;

/// <summary>AI02 "dựa vào bản đồ và mục đích chuyến đi" (chốt 05/12/2026): purpose mix, trip area, day grouping, meal times.</summary>
public class TripPlanningTests
{
    // Đà Lạt and Mũi Né are in the same province since 2025, about 110 km apart.
    private static (double Lat, double Lng) DaLat(int i) => (11.940 + i * 0.002, 108.440 + i * 0.002);
    private static (double Lat, double Lng) MuiNe(int i) => (10.930 + i * 0.002, 108.280 + i * 0.002);

    [Fact]
    public void The_purpose_sets_the_daily_mix_and_lodging_is_never_proposed()
    {
        var mixed = TripMix.For(null, 4);
        mixed.PerDay.Should().BeEquivalentTo(new Dictionary<string, int> { [TripMix.Sight] = 2, [TripMix.Food] = 1, [TripMix.Cafe] = 1 });
        TripMixText.DayPlan(mixed).Should().Be("2 điểm tham quan, 1 quán ăn, 1 quán cà phê");
        mixed.GroupOf("culture-history").Should().Be(TripMix.Sight);
        mixed.GroupOf("lodging").Should().BeNull();
        mixed.GroupOf("hospital").Should().BeNull();

        TripMix.For(TripPurpose.Food, 4).PerDay.Should().BeEquivalentTo(
            new Dictionary<string, int> { [TripMix.Food] = 2, [TripMix.Sight] = 1, [TripMix.Cafe] = 1 });
        var nature = TripMix.For(TripPurpose.Nature, 4);
        nature.PerDay.Should().BeEquivalentTo(new Dictionary<string, int> { [TripMix.Nature] = 2, [TripMix.Food] = 1, [TripMix.Cafe] = 1 });
        nature.GroupOf("sightseeing").Should().Be(TripMix.Sight, "groups of one purpose do not overlap");
        TripMix.For(TripPurpose.Culture, 3).PerDay.Should().BeEquivalentTo(
            new Dictionary<string, int> { [TripMix.Culture] = 2, [TripMix.Food] = 1 }, "a 3-place day takes the first 3 slots");
        TripMix.For(TripPurpose.Sightseeing, 4).PerDay[TripMix.Sight].Should().Be(3);
    }

    [Fact]
    public void Candidates_keep_every_kind_of_the_mix_even_when_one_kind_tops_the_ranking()
    {
        // AI01 often ranks restaurants first (there are thousands): 20 restaurants, then a hotel, 5 sights, 3 cafés.
        var ranked = Enumerable.Range(0, 20).Select(_ => (Guid.NewGuid(), "food"))
            .Append((Guid.NewGuid(), "lodging"))
            .Concat(Enumerable.Range(0, 5).Select(_ => (Guid.NewGuid(), "sightseeing")))
            .Concat(Enumerable.Range(0, 3).Select(_ => (Guid.NewGuid(), "cafe"))).ToList();

        var picked = TripMix.For(null, 4).Compose(ranked, days: 1, total: 10);

        var kinds = picked.Select(id => ranked.First(r => r.Item1 == id).Item2).ToList();
        kinds.Should().HaveCount(10).And.NotContain("lodging");
        kinds.Count(k => k == "sightseeing").Should().BeGreaterThanOrEqualTo(4, "2 sights a day: about 1.5 times that, plus one");
        kinds.Count(k => k == "cafe").Should().BeGreaterThanOrEqualTo(2);
        picked.Select(id => ranked.FindIndex(r => r.Item1 == id)).Should().BeInAscendingOrder("the ranking order is kept for the prompt");
    }

    [Fact]
    public void A_week_long_trip_still_gets_every_kind_in_a_list_of_30()
    {
        var ranked = Enumerable.Range(0, 60).Select(_ => (Guid.NewGuid(), "food"))
            .Concat(Enumerable.Range(0, 40).Select(_ => (Guid.NewGuid(), "nature")))
            .Concat(Enumerable.Range(0, 20).Select(_ => (Guid.NewGuid(), "cafe"))).ToList();

        var picked = TripMix.For(null, 4).Compose(ranked, days: 7, total: 30);

        var kinds = picked.Select(id => ranked.First(r => r.Item1 == id).Item2).ToList();
        kinds.Should().HaveCount(30);
        kinds.Count(k => k == "nature").Should().BeGreaterThanOrEqualTo(14, "2 sights a day for 7 days");
        kinds.Count(k => k == "food").Should().BeGreaterThanOrEqualTo(7);
        kinds.Count(k => k == "cafe").Should().BeGreaterThanOrEqualTo(7);
    }

    [Fact]
    public void The_trip_area_is_where_good_places_are_dense_and_grows_only_when_too_few_places_are_inside()
    {
        // The best ranked place is alone in Mũi Né; ten good places are in Đà Lạt and one about 20 km north of it.
        var north = (11.940 + 0.18, 108.440);
        var ranked = new[] { MuiNe(0) }.Concat(Enumerable.Range(0, 10).Select(DaLat)).Append(north).ToList();
        var centre = TripArea.DensestCentre(ranked)!.Value;
        centre.Lat.Should().BeGreaterThan(11.9, "Đà Lạt, not the lone place");

        TripArea.Within(ranked, p => p, [centre], TripArea.RadiusKm(1), needed: 5).Should().HaveCount(10).And.NotContain(MuiNe(0));
        TripArea.Within(ranked, p => p, [centre], TripArea.RadiusKm(1), needed: 11).Should().HaveCount(11, "too few inside: the radius grows")
            .And.Contain(north).And.NotContain(MuiNe(0));
        TripArea.Within(ranked, p => p, [centre], TripArea.RadiusKm(1), needed: 50).Should().NotContain(MuiNe(0),
            "the radius grows at most 4 times (about 76 km for one day)");
        TripArea.Within(ranked, p => p, [centre, MuiNe(0)], 15, needed: 5).Should().Contain(MuiNe(0), "a place the user named is a centre too");
        TripArea.RadiusKm(1).Should().Be(15);
        TripArea.RadiusKm(3).Should().Be(30);
        TripArea.RadiusKm(7).Should().Be(50);
    }

    private static PlanPlace At(string code, (double Lat, double Lng) p, string? group = TripMix.Sight, int? day = null) =>
        new(code, p.Lat, p.Lng, group, day);

    [Fact]
    public void Each_day_stays_in_one_area_whatever_days_the_model_gave()
    {
        // The model mixed both areas in both days; the map puts one area per day.
        var places = new[]
        {
            At("a1", DaLat(0)), At("b1", MuiNe(0)), At("a2", DaLat(1)), At("b2", MuiNe(1)),
            At("a3", DaLat(2), TripMix.Food), At("b3", MuiNe(2), TripMix.Food), At("a4", DaLat(3), TripMix.Cafe), At("b4", MuiNe(3), TripMix.Cafe),
        };

        var days = DayPlanner.Regroup(places, 2, TripMix.For(null, 4));

        days.Should().HaveCount(2);
        days.Select(d => d.Select(c => c[0]).Distinct().Single()).Should().BeEquivalentTo(['a', 'b']);
        days.Should().OnlyContain(d => d.Count == 4);
    }

    [Fact]
    public void A_day_asked_in_the_note_keeps_its_place_and_its_area()
    {
        var places = new[]
        {
            At("a1", DaLat(0)), At("a2", DaLat(1)), At("b1", MuiNe(0), day: 1), At("b2", MuiNe(1)), At("a3", DaLat(2)), At("b3", MuiNe(2)),
        };

        var days = DayPlanner.Regroup(places, 2, TripMix.For(null, 3));

        days[0].Should().BeEquivalentTo(["b1", "b2", "b3"], "Mũi Né was asked for day 1, its neighbours join it");
        days[1].Should().BeEquivalentTo(["a1", "a2", "a3"]);
    }

    [Fact]
    public void In_a_city_the_mix_decides_so_each_day_gets_one_meal()
    {
        // Both restaurants are next to each other; without the mix they would share a day.
        var places = new[]
        {
            At("f1", (10.7760, 106.7000), TripMix.Food), At("f2", (10.7761, 106.7001), TripMix.Food),
            At("s1", (10.7700, 106.6900)), At("s2", (10.7800, 106.7100)), At("s3", (10.7750, 106.6950)), At("s4", (10.7790, 106.7050)),
        };

        var days = DayPlanner.Regroup(places, 2, TripMix.For(null, 3));

        days.Should().OnlyContain(d => d.Count(c => c.StartsWith('f')) == 1);
    }

    [Fact]
    public void Free_days_are_numbered_so_that_the_trip_moves_on_without_going_back()
    {
        // West (fixed day 1), far east and middle: the middle area comes on day 2.
        (double, double) West(int i) => (10.80 + i * 0.001, 106.50 + i * 0.001);
        (double, double) Middle(int i) => (10.80 + i * 0.001, 106.80 + i * 0.001);
        (double, double) East(int i) => (10.80 + i * 0.001, 107.10 + i * 0.001);
        var places = new[]
        {
            At("w1", West(0), day: 1), At("w2", West(1)), At("e1", East(0)), At("e2", East(1)), At("m1", Middle(0)), At("m2", Middle(1)),
        };

        var days = DayPlanner.Regroup(places, 3, TripMix.For(TripPurpose.Sightseeing, 2));

        days.Select(d => d[0][0]).Should().Equal('w', 'm', 'e');
    }

    [Fact]
    public void Short_days_are_completed_nearby_with_the_missing_kind()
    {
        var ranked = new[]
        {
            At("s1", DaLat(0)), At("f1", MuiNe(0), TripMix.Food), At("s2", DaLat(1)), At("s3", DaLat(2)), At("f2", DaLat(3), TripMix.Food),
            At("c1", MuiNe(1), TripMix.Cafe),
        };
        IReadOnlyList<IReadOnlyList<string>> days = [["s1", "s2"], []];

        var filled = DayPlanner.Fill(days, ranked, 3, TripMix.For(null, 3));

        filled[0].Should().Equal("s1", "s2", "f2"); // the nearby restaurant, not a third sight (2 sights a day)
        filled[1].Should().Equal("f1", "c1", "s3"); // an empty day starts with the best ranked one left, then its neighbours
    }

    [Fact]
    public void Exhibits_of_one_museum_count_as_one_place_but_neighbouring_cafes_stay()
    {
        var ranked = new[]
        {
            (Name: "MiG-21", Kind: "sight", Lat: 10.8050, Lng: 106.6610), (Name: "UH-1", Kind: "sight", Lat: 10.8051, Lng: 106.6611),
            (Name: "Cà phê A", Kind: "cafe", Lat: 10.7700, Lng: 106.7000), (Name: "Cà phê B", Kind: "cafe", Lat: 10.7701, Lng: 106.7001),
            (Name: "Bảo tàng khác", Kind: "sight", Lat: 10.7800, Lng: 106.7000),
        };

        var kept = TripArea.DropNearDuplicates(ranked, x => (x.Lat, x.Lng), x => x.Kind == "sight");

        kept.Select(x => x.Name).Should().Equal("MiG-21", "Cà phê A", "Cà phê B", "Bảo tàng khác");
    }

    [Fact]
    public void Each_city_day_gets_its_share_of_every_kind()
    {
        // 2 days of "2 sights, 1 meal, 1 café"; both restaurants and both cafés are next to each other.
        var places = new[]
        {
            At("f1", (10.7760, 106.7000), TripMix.Food), At("f2", (10.7761, 106.7001), TripMix.Food),
            At("c1", (10.7762, 106.7002), TripMix.Cafe), At("c2", (10.7763, 106.7003), TripMix.Cafe),
            At("s1", (10.7700, 106.6900)), At("s2", (10.7710, 106.6910)), At("s3", (10.7800, 106.7100)), At("s4", (10.7810, 106.7110)),
        };

        var days = DayPlanner.Regroup(places, 2, TripMix.For(null, 4));

        days.Should().OnlyContain(d => d.Count(c => c[0] == 'f') == 1 && d.Count(c => c[0] == 'c') == 1 && d.Count(c => c[0] == 's') == 2);
    }

    [Fact]
    public void Extra_places_of_one_kind_go_but_places_the_user_asked_for_stay()
    {
        // The model picked 4 cafés and 1 sight for one day of "2 sights, 1 meal, 1 café"; c4 was named in the note.
        var places = new[]
        {
            At("c1", DaLat(0), TripMix.Cafe), At("c2", DaLat(1), TripMix.Cafe), At("s1", DaLat(2)), At("c3", DaLat(3), TripMix.Cafe),
            At("c4", DaLat(4), TripMix.Cafe),
        };

        var kept = DayPlanner.Trim(places, 1, TripMix.For(null, 4), new HashSet<string> { "c4" });

        kept.Select(p => p.Code).Should().Equal("s1", "c4");
    }

    [Fact]
    public void Two_restaurants_in_a_day_are_one_lunch_and_one_dinner()
    {
        RouteStop Stop(string name, double lng) => new(Guid.NewGuid(), name, 10.776, lng, 90, null);
        var stops = new[] { Stop("Quán 1", 106.700), Stop("Quán 2", 106.701), Stop("Cà phê", 106.702), Stop("Bảo tàng", 106.703) };

        var route = MealTimes.PlanDay(stops, [true, true, false, false], new DateTime(2026, 12, 12, 8, 0, 0), ItineraryDraftService.WaitKmPerHour);

        route.Warnings.Should().BeEmpty();
        var meals = route.Schedule.Where(s => s.Name.StartsWith("Quán")).Select(s => TimeOnly.FromDateTime(s.Arrival)).OrderBy(t => t).ToList();
        meals[0].Should().BeOnOrAfter(new TimeOnly(10, 30)).And.BeBefore(new TimeOnly(14, 0));
        meals[1].Should().BeOnOrAfter(new TimeOnly(17, 0), "the second meal is dinner, not a second lunch right after the first");
    }

    [Fact]
    public void Restaurants_are_planned_at_lunch_or_dinner_within_their_hours()
    {
        var unknown = MealTimes.Restrict(null)!;
        unknown.For(DayOfWeek.Monday).Should().Equal(MealTimes.Windows);

        var allDay = WeeklyOpeningHours.FromDays(WeeklyOpeningHours.Week.ToDictionary(d => d,
            _ => (IEnumerable<TimeRange>)[new TimeRange(new TimeOnly(7, 0), new TimeOnly(15, 0))]));
        MealTimes.Restrict(allDay)!.For(DayOfWeek.Friday).Should().Equal(new TimeRange(new TimeOnly(10, 30), new TimeOnly(14, 0)));

        var breakfast = WeeklyOpeningHours.FromDays(WeeklyOpeningHours.Week.ToDictionary(d => d,
            _ => (IEnumerable<TimeRange>)[new TimeRange(new TimeOnly(6, 0), new TimeOnly(10, 0))]));
        MealTimes.Restrict(breakfast).Should().BeSameAs(breakfast, "never open at meal times: its own hours are kept");
    }

    [Fact]
    public void With_a_waiting_cost_lunch_is_not_first_in_the_morning()
    {
        // The restaurant is the nearest to the others; free waiting would put it first and wait until 10:30.
        var lunch = new RouteStop(Guid.NewGuid(), "Quán ăn", 10.7760, 106.7000, 90, MealTimes.Restrict(null));
        var stops = new[]
        {
            lunch, new RouteStop(Guid.NewGuid(), "A", 10.7700, 106.6900, 90, null), new RouteStop(Guid.NewGuid(), "B", 10.7800, 106.7100, 90, null),
        };
        var start = new DateTime(2026, 12, 12, 8, 0, 0);

        var route = RouteOptimizer.Optimize(new RouteRequest(stops, start, WaitKmPerHour: ItineraryDraftService.WaitKmPerHour));

        route.Warnings.Should().BeEmpty();
        var meal = route.Schedule.Single(s => s.Id == lunch.Id);
        meal.Arrival.TimeOfDay.Should().BeGreaterThanOrEqualTo(new TimeSpan(10, 30, 0));
        meal.WaitMinutes.Should().BeLessThan(60);
        route.Schedule[0].Id.Should().NotBe(lunch.Id);
    }
}
