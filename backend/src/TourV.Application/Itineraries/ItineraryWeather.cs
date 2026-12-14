using FluentValidation;
using Microsoft.EntityFrameworkCore;
using TourV.Application.Abstractions;
using TourV.Application.Common;
using TourV.Application.Places;
using TourV.Domain.Common;
using TourV.Domain.Places;
using TourV.Domain.Trips;

namespace TourV.Application.Itineraries;

public enum WeatherAlertKind : byte { Rain = 0, HeavyRain = 1, Thunderstorm = 2, Heat = 3 }

public enum WeatherAlertLevel : byte { Warning = 0, Danger = 1 }

/// <summary>
/// One weather warning for a stop. Time: start of the 3-hour forecast slot (UTC). Value: rain chance 0-1 (Rain),
/// rain volume of the slot in mm (HeavyRain), temperature in °C (Heat), 0 (Thunderstorm).
/// </summary>
public sealed record WeatherAlertDto(WeatherAlertKind Kind, WeatherAlertLevel Level, DateTime Time, double Value);

/// <summary>
/// Weather while visiting a stop, given for every stop of the next 5 days even without a warning: temperature, description,
/// OpenWeather icon and humidity (%) of the first forecast slot of the visit, the most rain of a 3-hour slot during the
/// visit (mm), the highest rain chance during the visit, the warnings, and for an outdoor stop hit by rain the closest dry
/// daytime slot of the same day (local time).
/// </summary>
public sealed record ItemWeatherDto(Guid ItemId, DateTime Time, double Temperature, string Description, string WeatherIcon,
    double Humidity, double RainMm, double RainChance, IReadOnlyList<WeatherAlertDto> Alerts, TimeOnly? DrierTime);

/// <summary>HasForecast is false for past days and days beyond the 5-day forecast.</summary>
public sealed record DayWeatherDto(Guid DayId, DateOnly Date, bool HasForecast, WeatherDayDto? Summary, IReadOnlyList<ItemWeatherDto> Items);

public sealed record ItineraryWeatherDto(Guid ItineraryId, int AlertCount, IReadOnlyList<DayWeatherDto> Days, DateTime FetchedAt);

/// <summary>
/// P2 "cảnh báo thời tiết cho lịch trình": warnings for the stops of an itinerary, from the 3-hour slots of the free
/// OpenWeather 5 day forecast. Pure functions, unit tested.
/// <para>
/// Visit window (Vietnam time): planned time .. planned time + stay, or the daytime 06:00-18:00 when no time is planned.
/// A 3-hour slot counts when it overlaps the window.
/// </para>
/// <list type="bullet">
/// <item>Thunderstorm (OpenWeather icon 11x) and heavy rain (≥ 10 mm in a slot): danger, for every stop (travelling is hard too).</item>
/// <item>Rain chance ≥ 60 %: warning, outdoor stops only (not repeated when heavy rain is already reported).</item>
/// <item>Heat ≥ 35 °C ("nắng nóng"): warning, ≥ 37 °C ("nắng nóng gay gắt"): danger, outdoor stops only.</item>
/// </list>
/// </summary>
public static class ItineraryWeatherAdvisor
{
    public const double RainChanceThreshold = 0.6;
    public const double HeavyRainMm = 10;
    public const double HeatCelsius = 35;
    public const double SevereHeatCelsius = 37;
    /// <summary>A slot is dry below this rain chance and below <see cref="DryRainMm"/>.</summary>
    public const double DryRainChance = 0.3;
    public const double DryRainMm = 1;
    /// <summary>Forecast horizon of the free plan: today + 5 days (Vietnam time).</summary>
    public const int ForecastDays = 5;

    private static readonly TimeOnly DayStart = new(6, 0);
    private static readonly TimeOnly DayEnd = new(18, 0);
    /// <summary>Latest start of a daytime slot proposed as a drier time (16:00-19:00 is still mostly daylight).</summary>
    private static readonly TimeOnly LastDaytimeSlotStart = new(16, 0);
    private static readonly TimeSpan SlotLength = TimeSpan.FromHours(3);

    private sealed record LocalSlot(ForecastSlot Slot, DateTime Start);

    public static ItemWeatherDto? EvaluateItem(Guid itemId, DateOnly date, TimeOnly? plannedTime, int stayMinutes, bool isOutdoor,
        IReadOnlyList<ForecastSlot> slots)
    {
        var from = date.ToDateTime(plannedTime ?? DayStart);
        var to = plannedTime is null ? date.ToDateTime(DayEnd) : from.AddMinutes(Math.Max(stayMinutes, 1));
        var local = slots.Select(s => new LocalSlot(s, VietnamTime.ToLocal(s.TimeUtc))).OrderBy(s => s.Start).ToList();
        var window = local.Where(s => s.Start < to && s.Start + SlotLength > from).ToList();
        if (window.Count == 0) return null;

        var alerts = new List<WeatherAlertDto>();
        var storm = window.FirstOrDefault(s => IsThunderstorm(s.Slot));
        if (storm is not null) alerts.Add(new(WeatherAlertKind.Thunderstorm, WeatherAlertLevel.Danger, storm.Slot.TimeUtc, 0));

        var heavy = window.Where(s => s.Slot.RainMm >= HeavyRainMm).MaxBy(s => s.Slot.RainMm);
        if (heavy is not null)
            alerts.Add(new(WeatherAlertKind.HeavyRain, WeatherAlertLevel.Danger, heavy.Slot.TimeUtc, Math.Round(heavy.Slot.RainMm, 1)));

        if (isOutdoor)
        {
            // not repeated when a thunderstorm or heavy rain is already reported
            var wet = window.Where(s => s.Slot.RainChance >= RainChanceThreshold).MaxBy(s => s.Slot.RainChance);
            if (wet is not null && heavy is null && storm is null)
                alerts.Add(new(WeatherAlertKind.Rain, WeatherAlertLevel.Warning, wet.Slot.TimeUtc, Math.Round(wet.Slot.RainChance, 2)));

            var hot = window.Where(s => s.Slot.MaxTemperature >= HeatCelsius).MaxBy(s => s.Slot.MaxTemperature);
            if (hot is not null)
                alerts.Add(new(WeatherAlertKind.Heat,
                    hot.Slot.MaxTemperature >= SevereHeatCelsius ? WeatherAlertLevel.Danger : WeatherAlertLevel.Warning,
                    hot.Slot.TimeUtc, Math.Round(hot.Slot.MaxTemperature)));
        }

        // An outdoor stop with a planned time that gets wet: propose the closest dry daytime slot of the same day.
        TimeOnly? drier = null;
        if (isOutdoor && plannedTime is { } planned && alerts.Any(a => a.Kind is not WeatherAlertKind.Heat))
        {
            drier = local
                .Where(s => DateOnly.FromDateTime(s.Start) == date && !window.Contains(s) && IsDry(s.Slot))
                .Select(s => TimeOnly.FromDateTime(s.Start))
                .Where(t => t >= DayStart && t <= LastDaytimeSlotStart)
                .OrderBy(t => Math.Abs((t.ToTimeSpan() - planned.ToTimeSpan()).TotalMinutes))
                .Select(t => (TimeOnly?)t)
                .FirstOrDefault();
        }

        var first = window[0].Slot;
        return new ItemWeatherDto(itemId, first.TimeUtc, Math.Round(first.Temperature), first.Description, first.Icon,
            Math.Round(first.Humidity), Math.Round(window.Max(s => s.Slot.RainMm), 1), Math.Round(window.Max(s => s.Slot.RainChance), 2),
            alerts, drier);
    }

    /// <summary>
    /// Weather of every day of the itinerary. <paramref name="slotsFor"/> returns the forecast at a stop (null: no forecast).
    /// The day summary uses the forecast at the first stop of the day that has one.
    /// </summary>
    public static ItineraryWeatherDto Evaluate(ItineraryDto itinerary, DateOnly today, DateTime nowUtc,
        Func<ItineraryPlaceDto, IReadOnlyList<ForecastSlot>?> slotsFor)
    {
        var days = itinerary.Days.Select(day =>
        {
            if (!HasForecast(day.Date, today)) return new DayWeatherDto(day.Id, day.Date, false, null, []);
            WeatherDayDto? summary = null;
            var items = new List<ItemWeatherDto>();
            foreach (var item in day.Items)
            {
                var slots = slotsFor(item.Place);
                if (slots is null) continue;
                summary ??= WeatherSummarizer.Summarize(slots, nowUtc)?.Days.FirstOrDefault(d => d.Date == day.Date);
                if (EvaluateItem(item.Id, day.Date, item.PlannedTime, item.StayMinutes, item.Place.IsOutdoor, slots) is { } w) items.Add(w);
            }
            return new DayWeatherDto(day.Id, day.Date, true, summary, items);
        }).ToList();
        return new ItineraryWeatherDto(itinerary.Id, days.Sum(d => d.Items.Sum(i => i.Alerts.Count)), days, nowUtc);
    }

    public static bool HasForecast(DateOnly date, DateOnly today) => date >= today && date <= today.AddDays(ForecastDays);

    private static bool IsThunderstorm(ForecastSlot s) => s.Icon.StartsWith("11", StringComparison.Ordinal);

    private static bool IsDry(ForecastSlot s) => s.RainChance < DryRainChance && s.RainMm < DryRainMm && !IsThunderstorm(s);
}

/// <summary>One stop of an unsaved AI02 draft: the place, the estimated arrival time and the stay.</summary>
public sealed record WeatherPreviewItem(Guid PlaceId, TimeOnly? Time, int StayMinutes = 60);
public sealed record WeatherPreviewDay(DateOnly Date, IReadOnlyList<WeatherPreviewItem> Items);
/// <summary>AI02 draft (kept on the phone until saved): its days and stops in the current order.</summary>
public sealed record WeatherPreviewRequest(IReadOnlyList<WeatherPreviewDay> Days);

public interface IItineraryWeatherService
{
    Task<ItineraryWeatherDto> GetAsync(Guid userId, Guid itineraryId, CancellationToken ct);

    /// <summary>
    /// Same weather for an AI02 draft that is not saved yet. Days have no id (Guid.Empty) and each stop is identified by
    /// its place id. Unknown or unapproved places are left out.
    /// </summary>
    Task<ItineraryWeatherDto> PreviewAsync(WeatherPreviewRequest request, CancellationToken ct);
}

/// <summary>
/// Fetches the forecast for the stops of the days within the forecast horizon, then applies
/// <see cref="ItineraryWeatherAdvisor"/>. Stops are grouped by ~10 km cell so a long itinerary only needs a few
/// OpenWeather calls (weather hardly changes inside a cell).
/// </summary>
public sealed class ItineraryWeatherService(IItineraryService itineraries, IWeatherService weather, IAppDbContext db, TimeProvider clock)
    : IItineraryWeatherService
{
    /// <summary>Upper bound of forecast calls for one itinerary; stops in further cells get no forecast.</summary>
    public const int MaxCells = 12;

    public async Task<ItineraryWeatherDto> GetAsync(Guid userId, Guid itineraryId, CancellationToken ct) =>
        await EvaluateAsync(await itineraries.GetAsync(userId, itineraryId, ct), ct); // same visibility rules as the itinerary itself

    public async Task<ItineraryWeatherDto> PreviewAsync(WeatherPreviewRequest request, CancellationToken ct)
    {
        var ids = request.Days.SelectMany(d => d.Items).Select(i => i.PlaceId).Distinct().ToList();
        var places = await db.Places.AsNoTracking()
            .Where(p => ids.Contains(p.Id) && p.Status == PlaceStatus.Approved && !p.IsDeleted)
            .Select(p => new ItineraryPlaceDto(p.Id, p.Name, string.Empty, null, null, p.Location.Y, p.Location.X, null, p.IsOutdoor, p.ProvinceId))
            .ToDictionaryAsync(p => p.Id, ct);
        var days = request.Days.Select((d, n) => new ItineraryDayDto(Guid.Empty, n + 1, d.Date, null,
            d.Items.Where(i => places.ContainsKey(i.PlaceId))
                .Select((i, k) => new ItineraryItemDto(i.PlaceId, places[i.PlaceId], k + 1, i.Time, i.StayMinutes, null)).ToList())).ToList();
        var draft = new ItineraryDto(Guid.Empty, string.Empty, request.Days.Min(d => d.Date), false, ItinerarySource.Ai, null, null, false,
            days, clock.GetUtcNow().UtcDateTime);
        return await EvaluateAsync(draft, ct);
    }

    private async Task<ItineraryWeatherDto> EvaluateAsync(ItineraryDto it, CancellationToken ct)
    {
        var today = VietnamTime.Today(clock);
        var cells = it.Days.Where(d => ItineraryWeatherAdvisor.HasForecast(d.Date, today))
            .SelectMany(d => d.Items).Select(i => Cell(i.Place)).Distinct().Take(MaxCells).ToList();

        var fetched = await Task.WhenAll(cells.Select(async c => (Cell: c, Slots: await weather.GetSlotsAsync(c.Lat, c.Lng, ct))));
        if (fetched.Length > 0 && fetched.All(f => f.Slots is null))
            throw new AppException(503, "weather_unavailable", Messages.WeatherUnavailable);

        var byCell = fetched.Where(f => f.Slots is not null).ToDictionary(f => f.Cell, f => f.Slots!);
        return ItineraryWeatherAdvisor.Evaluate(it, today, clock.GetUtcNow().UtcDateTime, p => byCell.GetValueOrDefault(Cell(p)));
    }

    private static (double Lat, double Lng) Cell(ItineraryPlaceDto p) => (Math.Round(p.Latitude, 1), Math.Round(p.Longitude, 1));
}

internal sealed class WeatherPreviewRequestValidator : AbstractValidator<WeatherPreviewRequest>
{
    public WeatherPreviewRequestValidator()
    {
        RuleFor(x => x.Days).NotNull().Must(d => d.Count is >= 1 and <= Itinerary.MaxDays).WithMessage(Messages.ItineraryDays(Itinerary.MaxDays));
        RuleForEach(x => x.Days).ChildRules(day =>
        {
            day.RuleFor(d => d.Items).NotNull().Must(i => i.Count <= ItineraryItem.MaxPerDay)
                .WithMessage(Messages.ItineraryDayFull(ItineraryItem.MaxPerDay));
            day.RuleForEach(d => d.Items).ChildRules(item =>
                item.RuleFor(i => i.StayMinutes).InclusiveBetween(5, 720).WithMessage(Messages.StayMinutesRange));
        });
    }
}
