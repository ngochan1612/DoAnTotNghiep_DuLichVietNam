using TourV.Domain.Common;
using TourV.Domain.Places;

namespace TourV.Application.Places;

/// <summary>Turns domain values into DTO pieces shared by several services.</summary>
public static class PlaceMapping
{
    /// <summary>1 = Monday ... 7 = Sunday.</summary>
    public static int IsoDay(DayOfWeek day) => day == DayOfWeek.Sunday ? 7 : (int)day;

    public static OpeningHoursDto? ToDto(string? json, string? text, DateTime vietnamNow)
    {
        var hours = WeeklyOpeningHours.FromJson(json);
        if (hours is null)
            return string.IsNullOrWhiteSpace(text) ? null : new OpeningHoursDto(text, false, [], null);

        var days = WeeklyOpeningHours.Week
            .Select(d => new OpeningDayDto(IsoDay(d), hours.For(d).Select(r => r.ToString()).ToList(), d == vietnamNow.DayOfWeek))
            .ToList();
        return new OpeningHoursDto(text, hours.AlwaysOpen, days, hours.IsOpenAt(vietnamNow));
    }

    public static string NormalizeOpeningHours(string? text, out string? json)
    {
        json = null;
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        var trimmed = text.Trim();
        if (OpeningHoursParser.TryParse(trimmed, out var hours)) json = hours!.ToJson();
        return trimmed;
    }

    public static double RoundRating(double value) => Math.Round(value, 1, MidpointRounding.AwayFromZero);

    public static double Score(int count, double average, double globalMean) =>
        RoundRating(BayesianRating.Score(count, average, globalMean));

    public static string StatusName(PlaceStatus status) => status switch
    {
        PlaceStatus.Pending => "pending",
        PlaceStatus.Approved => "approved",
        PlaceStatus.Rejected => "rejected",
        _ => status.ToString().ToLowerInvariant(),
    };

    public static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Trimmed and cut to the column length, so one long OSM tag cannot fail a whole import batch.</summary>
    public static string? Clip(string? value, int maxLength) =>
        Trimmed(value) is { } t && t.Length > maxLength ? t[..maxLength].TrimEnd() : Trimmed(value);

    public static double KmBetween(double lat1, double lng1, double lat2, double lng2) =>
        Math.Round(Geo.HaversineMeters(lat1, lng1, lat2, lng2) / 1000, 2);
}
