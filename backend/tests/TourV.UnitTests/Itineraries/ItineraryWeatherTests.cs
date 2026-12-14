using FluentAssertions;
using TourV.Application.Itineraries;
using TourV.Application.Places;
using TourV.Domain.Trips;

namespace TourV.UnitTests.Itineraries;

/// <summary>P2: weather warnings for itinerary stops (3-hour slots of the 5-day forecast, Vietnam time).</summary>
public class ItineraryWeatherTests
{
    private static readonly DateOnly Day = new(2026, 12, 1);

    /// <summary>
    /// The 8 slots of a Vietnam date (local starts 01, 04, 07, 10, 13, 16, 19, 22). Dry and 28 °C unless
    /// <paramref name="change"/> says otherwise for a local hour.
    /// </summary>
    private static List<ForecastSlot> Slots(DateOnly date, Func<int, ForecastSlot, ForecastSlot>? change = null) =>
        new[] { 1, 4, 7, 10, 13, 16, 19, 22 }.Select(h =>
        {
            var slot = new ForecastSlot(date.ToDateTime(new TimeOnly(h, 0)).AddHours(-7), 28, 27, 29, "trời quang", "01d", 0.05);
            return change is null ? slot : change(h, slot);
        }).ToList();

    private static DateTime Utc(DateOnly date, int localHour) => date.ToDateTime(new TimeOnly(localHour, 0)).AddHours(-7);

    [Fact]
    public void Outdoor_stop_in_a_rainy_slot_gets_a_rain_warning_and_the_closest_dry_time()
    {
        var slots = Slots(Day, (h, s) => h switch
        {
            13 => s with { RainChance = 0.8, RainMm = 2, Icon = "10d" },
            10 => s with { RainChance = 0.5 }, // not dry, below the warning threshold
            _ => s,
        });

        var w = ItineraryWeatherAdvisor.EvaluateItem(Guid.NewGuid(), Day, new TimeOnly(13, 30), 60, isOutdoor: true, slots)!;

        w.Alerts.Should().ContainSingle().Which.Should().Be(
            new WeatherAlertDto(WeatherAlertKind.Rain, WeatherAlertLevel.Warning, Utc(Day, 13), 0.8));
        w.RainChance.Should().Be(0.8);
        w.DrierTime.Should().Be(new TimeOnly(16, 0), "16:00 is 2.5 h away, 07:00 is 6.5 h away and 10:00 is not dry");
    }

    [Fact]
    public void Indoor_stop_ignores_rain_but_not_thunderstorms_or_heavy_rain()
    {
        var rainy = Slots(Day, (h, s) => h == 13 ? s with { RainChance = 0.8, RainMm = 2 } : s);
        var indoor = ItineraryWeatherAdvisor.EvaluateItem(Guid.NewGuid(), Day, new TimeOnly(13, 0), 90, isOutdoor: false, rainy)!;
        indoor.Alerts.Should().BeEmpty();
        indoor.DrierTime.Should().BeNull();

        var storm = Slots(Day, (h, s) => h == 13 ? s with { RainChance = 0.9, RainMm = 12.34, Icon = "11d" } : s);
        var w = ItineraryWeatherAdvisor.EvaluateItem(Guid.NewGuid(), Day, new TimeOnly(13, 0), 90, isOutdoor: false, storm)!;
        w.Alerts.Should().BeEquivalentTo(new[]
        {
            new WeatherAlertDto(WeatherAlertKind.Thunderstorm, WeatherAlertLevel.Danger, Utc(Day, 13), 0),
            new WeatherAlertDto(WeatherAlertKind.HeavyRain, WeatherAlertLevel.Danger, Utc(Day, 13), 12.3),
        });

        var outdoor = ItineraryWeatherAdvisor.EvaluateItem(Guid.NewGuid(), Day, new TimeOnly(13, 0), 90, isOutdoor: true, storm)!;
        outdoor.Alerts.Select(a => a.Kind).Should().BeEquivalentTo([WeatherAlertKind.Thunderstorm, WeatherAlertKind.HeavyRain],
            "the rain chance warning is not repeated next to heavier warnings");
    }

    [Theory]
    [InlineData(34.9, null)]
    [InlineData(35, WeatherAlertLevel.Warning)]
    [InlineData(37.2, WeatherAlertLevel.Danger)]
    public void Heat_is_reported_for_outdoor_stops_only(double max, WeatherAlertLevel? expected)
    {
        var slots = Slots(Day, (h, s) => h == 13 ? s with { Temperature = max - 1, MaxTemperature = max } : s);

        var outdoor = ItineraryWeatherAdvisor.EvaluateItem(Guid.NewGuid(), Day, new TimeOnly(14, 0), 60, isOutdoor: true, slots)!;
        var indoor = ItineraryWeatherAdvisor.EvaluateItem(Guid.NewGuid(), Day, new TimeOnly(14, 0), 60, isOutdoor: false, slots)!;

        if (expected is null) outdoor.Alerts.Should().BeEmpty();
        else outdoor.Alerts.Should().ContainSingle(a => a.Kind == WeatherAlertKind.Heat && a.Level == expected && a.Value == Math.Round(max));
        indoor.Alerts.Should().BeEmpty();
        outdoor.DrierTime.Should().BeNull("heat is not about rain");
    }

    [Fact]
    public void Without_a_planned_time_the_daytime_counts()
    {
        var nightStorm = Slots(Day, (h, s) => h == 22 ? s with { Icon = "11n", RainChance = 0.9 } : s);
        ItineraryWeatherAdvisor.EvaluateItem(Guid.NewGuid(), Day, null, 60, isOutdoor: true, nightStorm)!
            .Alerts.Should().BeEmpty("22:00-01:00 is outside 06:00-18:00");

        var afternoonStorm = Slots(Day, (h, s) => h == 16 ? s with { Icon = "11d", RainChance = 0.9 } : s);
        var w = ItineraryWeatherAdvisor.EvaluateItem(Guid.NewGuid(), Day, null, 60, isOutdoor: true, afternoonStorm)!;
        w.Alerts.Should().ContainSingle().Which.Kind.Should().Be(WeatherAlertKind.Thunderstorm);
        w.DrierTime.Should().BeNull("no planned time to move");
    }

    [Fact]
    public void Stop_outside_the_forecast_has_no_weather()
    {
        ItineraryWeatherAdvisor.EvaluateItem(Guid.NewGuid(), Day.AddDays(1), new TimeOnly(9, 0), 60, true, Slots(Day)).Should().BeNull();
    }

    [Fact]
    public void Stop_without_a_warning_still_gets_its_weather_with_humidity_and_rain()
    {
        var slots = Slots(Day, (h, s) => h switch
        {
            13 => s with { Description = "mây thưa", Icon = "02d", Humidity = 70, RainMm = 0.4 },
            16 => s with { Humidity = 60, RainMm = 0.9, RainChance = 0.25 },
            _ => s,
        });

        var w = ItineraryWeatherAdvisor.EvaluateItem(Guid.NewGuid(), Day, new TimeOnly(15, 0), 120, isOutdoor: true, slots)!;

        w.Alerts.Should().BeEmpty();
        w.Temperature.Should().Be(28);
        w.Description.Should().Be("mây thưa", "the first slot of the visit (13:00-16:00)");
        w.WeatherIcon.Should().Be("02d");
        w.Humidity.Should().Be(70);
        w.RainMm.Should().Be(0.9, "the wettest slot of the visit 15:00-17:00");
        w.RainChance.Should().Be(0.25);
    }

    [Fact]
    public void Itinerary_days_beyond_the_5_day_forecast_have_no_weather_and_alerts_are_counted()
    {
        var today = Day;
        ItineraryPlaceDto Place(bool outdoor) => new(Guid.NewGuid(), "Điểm", "Thiên nhiên", null, null, 11.94, 108.44, null, outdoor);
        ItineraryItemDto Item(bool outdoor, int hour) => new(Guid.NewGuid(), Place(outdoor), 0, new TimeOnly(hour, 0), 60, null);
        var days = new[]
        {
            new ItineraryDayDto(Guid.NewGuid(), 1, today.AddDays(1), null, [Item(true, 13), Item(false, 13), Item(true, 7)]),
            new ItineraryDayDto(Guid.NewGuid(), 2, today.AddDays(2), null, []),
            new ItineraryDayDto(Guid.NewGuid(), 3, today.AddDays(6), null, [Item(true, 13)]),
        };
        var it = new ItineraryDto(Guid.NewGuid(), "Đà Lạt", today.AddDays(1), false, ItinerarySource.Manual, null, null, true, days, DateTime.UtcNow);
        var slots = Enumerable.Range(0, 6).SelectMany(d => Slots(today.AddDays(d), (h, s) => h == 13 ? s with { RainChance = 0.7 } : s)).ToList();

        var w = ItineraryWeatherAdvisor.Evaluate(it, today, Utc(today, 9), _ => slots);

        w.Days.Select(d => d.HasForecast).Should().Equal(true, true, false);
        w.Days[0].Items.Should().HaveCount(3);
        w.Days[0].Summary!.Date.Should().Be(today.AddDays(1));
        w.Days[2].Items.Should().BeEmpty();
        w.AlertCount.Should().Be(1, "only the outdoor stop at 13:00 is rained on");
    }
}

/// <summary>Forecasts are cached by position rounded to 2 decimals for 1-2 hours (free OpenWeather quota).</summary>
public class WeatherCacheTests
{
    private sealed class CountingClient : IWeatherClient
    {
        public List<(double Lat, double Lng)> Calls { get; } = [];
        public Task<IReadOnlyList<ForecastSlot>?> GetForecastAsync(double latitude, double longitude, CancellationToken ct)
        {
            Calls.Add((latitude, longitude));
            return Task.FromResult<IReadOnlyList<ForecastSlot>?>([new ForecastSlot(DateTime.UtcNow, 28, 27, 29, "trời quang", "01d", 0)]);
        }
    }

    [Fact]
    public async Task Nearby_stops_share_one_forecast_call_and_the_cache_lasts_one_to_two_hours()
    {
        var client = new CountingClient();
        var service = new WeatherService(null!, client, new Microsoft.Extensions.Caching.Memory.MemoryCache(
            new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions()), TimeProvider.System);

        await service.GetSlotsAsync(11.9404, 108.4583, default);
        await service.GetSlotsAsync(11.9412, 108.4561, default); // same 2-decimal position 11.94, 108.46
        await service.GetSlotsAsync(11.9600, 108.4583, default);

        client.Calls.Should().Equal((11.94, 108.46), (11.96, 108.46));
        WeatherService.CacheTtl.Should().BeGreaterThanOrEqualTo(TimeSpan.FromHours(1)).And.BeLessThanOrEqualTo(TimeSpan.FromHours(2));
    }
}
