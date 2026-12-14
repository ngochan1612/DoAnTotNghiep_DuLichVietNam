using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TourV.Application.Places;

namespace TourV.Infrastructure.Weather;

public sealed class OpenWeatherOptions
{
    public const string Section = "OpenWeather";
    public string ApiKey { get; set; } = string.Empty;
    public string BaseUrl { get; set; } = "https://api.openweathermap.org/data/2.5/";
}

/// <summary>OpenWeather 5 day / 3 hour forecast (free plan), metric units, Vietnamese descriptions.</summary>
public sealed class OpenWeatherClient(HttpClient http, IOptions<OpenWeatherOptions> options, ILogger<OpenWeatherClient> logger) : IWeatherClient
{
    public async Task<IReadOnlyList<ForecastSlot>?> GetForecastAsync(double latitude, double longitude, CancellationToken ct)
    {
        var key = options.Value.ApiKey;
        if (string.IsNullOrWhiteSpace(key)) return null;

        var url = string.Create(CultureInfo.InvariantCulture,
            $"{options.Value.BaseUrl.TrimEnd('/')}/forecast?lat={latitude:F4}&lon={longitude:F4}&units=metric&lang=vi&appid={Uri.EscapeDataString(key)}");
        try
        {
            using var response = await http.GetAsync(url, ct);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("OpenWeather returned {Status}", (int)response.StatusCode);
                return null;
            }
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            var slots = new List<ForecastSlot>();
            foreach (var item in doc.RootElement.GetProperty("list").EnumerateArray())
            {
                var main = item.GetProperty("main");
                var weather = item.GetProperty("weather")[0];
                slots.Add(new ForecastSlot(
                    DateTimeOffset.FromUnixTimeSeconds(item.GetProperty("dt").GetInt64()).UtcDateTime,
                    main.GetProperty("temp").GetDouble(),
                    main.GetProperty("temp_min").GetDouble(),
                    main.GetProperty("temp_max").GetDouble(),
                    weather.GetProperty("description").GetString() ?? string.Empty,
                    weather.GetProperty("icon").GetString() ?? "01d",
                    item.TryGetProperty("pop", out var pop) ? pop.GetDouble() : 0,
                    main.TryGetProperty("humidity", out var humidity) ? humidity.GetDouble() : 0,
                    // "rain": { "3h": mm } is only present when rain is forecast for the slot
                    item.TryGetProperty("rain", out var rain) && rain.TryGetProperty("3h", out var rain3h) ? rain3h.GetDouble() : 0));
            }
            return slots;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException or KeyNotFoundException)
        {
            // The API key is in the URL: never log the URL itself.
            logger.LogWarning("OpenWeather request failed: {Error}", ex.GetType().Name);
            return null;
        }
    }
}
