using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using TourV.Application.Abstractions;
using TourV.Application.Common;
using TourV.Domain.Common;
using TourV.Domain.Places;

namespace TourV.Application.Places;

/// <summary>
/// One 3-hour slot of the OpenWeather 5 day / 3 hour forecast (free plan). Humidity in %, RainMm is the rain
/// volume of the 3 hours (0 when the slot has no rain).
/// </summary>
public sealed record ForecastSlot(DateTime TimeUtc, double Temperature, double MinTemperature, double MaxTemperature,
    string Description, string Icon, double RainChance, double Humidity = 0, double RainMm = 0);

/// <summary>Weather provider (OpenWeather in Infrastructure). Returns null when not configured or unavailable.</summary>
public interface IWeatherClient
{
    Task<IReadOnlyList<ForecastSlot>?> GetForecastAsync(double latitude, double longitude, CancellationToken ct);
}

/// <summary>Groups 3-hour slots into days in Vietnam time (UTC+7). Pure function, unit tested.</summary>
public static class WeatherSummarizer
{
    public static WeatherDto? Summarize(IReadOnlyList<ForecastSlot> slots, DateTime nowUtc)
    {
        if (slots.Count == 0) return null;
        var ordered = slots.OrderBy(s => s.TimeUtc).ToList();
        // The slot that covers "now" (or the first future one).
        var current = ordered.LastOrDefault(s => s.TimeUtc <= nowUtc) ?? ordered[0];

        var days = ordered
            .GroupBy(s => DateOnly.FromDateTime(VietnamTime.ToLocal(s.TimeUtc)))
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                // Representative icon/description: the most frequent daytime condition (06:00-18:00 local).
                var daytime = g.Where(s => VietnamTime.ToLocal(s.TimeUtc).Hour is >= 6 and <= 18).ToList();
                var pool = daytime.Count > 0 ? daytime : g.ToList();
                var main = pool.GroupBy(s => s.Icon.TrimEnd('d', 'n'))
                    .OrderByDescending(x => x.Count()).ThenByDescending(x => x.Max(s => s.RainChance))
                    .First().First();
                return new WeatherDayDto(g.Key,
                    Math.Round(g.Min(s => s.MinTemperature)), Math.Round(g.Max(s => s.MaxTemperature)),
                    main.Description, main.Icon.TrimEnd('n') + (main.Icon.EndsWith('n') ? "d" : ""),
                    Math.Round(g.Max(s => s.RainChance), 2),
                    Math.Round(g.Average(s => s.Humidity)),
                    Math.Round(g.Sum(s => s.RainMm), 1));
            })
            .ToList();

        return new WeatherDto(
            new WeatherSlotDto(current.TimeUtc, Math.Round(current.Temperature), current.Description, current.Icon, current.RainChance,
                Math.Round(current.Humidity)),
            days, nowUtc);
    }
}

public interface IWeatherService
{
    Task<WeatherDto> GetForPlaceAsync(Guid placeId, CancellationToken ct);

    /// <summary>3-hour forecast slots at a position; null when the weather service is not configured or unavailable.</summary>
    Task<IReadOnlyList<ForecastSlot>?> GetSlotsAsync(double latitude, double longitude, CancellationToken ct);
}

/// <summary>
/// DD03 weather (also used by the itinerary weather and the post weather tag). Forecasts are cached in memory for
/// <see cref="CacheTtl"/> per position rounded to 2 decimals (~1 km) to stay within the free OpenWeather quota; the
/// 3-hour slots change little in that time.
/// </summary>
public sealed class WeatherService(IAppDbContext db, IWeatherClient client, IMemoryCache cache, TimeProvider clock) : IWeatherService
{
    public static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(90);

    public async Task<WeatherDto> GetForPlaceAsync(Guid placeId, CancellationToken ct)
    {
        var location = await db.Places.AsNoTracking()
            .Where(p => p.Id == placeId && p.Status == PlaceStatus.Approved)
            .Select(p => new { Lat = p.Location.Y, Lng = p.Location.X })
            .FirstOrDefaultAsync(ct)
            ?? throw AppException.NotFound(Messages.PlaceNotFound);

        var slots = await GetSlotsAsync(location.Lat, location.Lng, ct);
        return (slots is null ? null : WeatherSummarizer.Summarize(slots, clock.GetUtcNow().UtcDateTime))
               ?? throw new AppException(503, "weather_unavailable", Messages.WeatherUnavailable);
    }

    public async Task<IReadOnlyList<ForecastSlot>?> GetSlotsAsync(double latitude, double longitude, CancellationToken ct)
    {
        var lat = Math.Round(latitude, 2);
        var lng = Math.Round(longitude, 2);
        var key = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"forecast:{lat:F2}:{lng:F2}");
        if (cache.TryGetValue(key, out IReadOnlyList<ForecastSlot>? cached) && cached is not null) return cached;

        var slots = await client.GetForecastAsync(lat, lng, ct);
        if (slots is { Count: > 0 }) cache.Set(key, slots, CacheTtl);
        return slots;
    }
}
