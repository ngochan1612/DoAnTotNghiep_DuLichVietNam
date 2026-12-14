using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TourV.Domain.Places;

/// <summary>
/// An opening interval within one day. Close &lt;= Open means the interval runs past midnight
/// ("18:00-02:00"); Close == 00:00 means "until midnight" ("08:00-24:00").
/// </summary>
public readonly record struct TimeRange(TimeOnly Open, TimeOnly Close)
{
    public bool CrossesMidnight => Close <= Open;

    public override string ToString() =>
        $"{Open:HH\\:mm}-{(Close == TimeOnly.MinValue && Open != TimeOnly.MinValue ? "24:00" : Close.ToString("HH\\:mm", CultureInfo.InvariantCulture))}";
}

/// <summary>Weekly opening hours of a place. Days without ranges are closed.</summary>
public sealed class WeeklyOpeningHours
{
    /// <summary>Monday first, matching OSM ("Mo".."Su").</summary>
    public static readonly DayOfWeek[] Week =
        [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday];

    private static readonly string[] DayKeys = ["mo", "tu", "we", "th", "fr", "sa", "su"];

    private readonly Dictionary<DayOfWeek, List<TimeRange>> _days;

    private WeeklyOpeningHours(bool alwaysOpen, Dictionary<DayOfWeek, List<TimeRange>> days)
    {
        AlwaysOpen = alwaysOpen;
        _days = days;
    }

    public bool AlwaysOpen { get; }

    public static WeeklyOpeningHours TwentyFourSeven() => new(true, Week.ToDictionary(d => d, _ => new List<TimeRange>()));

    public static WeeklyOpeningHours FromDays(IDictionary<DayOfWeek, IEnumerable<TimeRange>> days) =>
        new(false, Week.ToDictionary(d => d, d => days.TryGetValue(d, out var r) ? r.OrderBy(x => x.Open).ToList() : []));

    public IReadOnlyList<TimeRange> For(DayOfWeek day) => _days[day];

    public bool IsOpenAt(DayOfWeek day, TimeOnly time)
    {
        if (AlwaysOpen) return true;
        foreach (var r in _days[day])
        {
            if (r.CrossesMidnight ? time >= r.Open : time >= r.Open && time < r.Close) return true;
        }
        // An overnight interval that started the previous day
        var previous = (DayOfWeek)(((int)day + 6) % 7);
        return _days[previous].Any(r => r.CrossesMidnight && r.Close != TimeOnly.MinValue && time < r.Close);
    }

    public bool IsOpenAt(DateTime localTime) => IsOpenAt(localTime.DayOfWeek, TimeOnly.FromDateTime(localTime));

    /// <summary>Is the place open for the whole visit [start, start + duration)? Checked minute by minute at range edges.</summary>
    public bool IsOpenDuring(DateTime localStart, TimeSpan duration)
    {
        if (AlwaysOpen) return true;
        if (duration <= TimeSpan.Zero) return IsOpenAt(localStart);
        for (var t = localStart; t < localStart + duration; t = t.AddMinutes(5))
            if (!IsOpenAt(t)) return false;
        return IsOpenAt(localStart + duration - TimeSpan.FromMinutes(1));
    }

    public string ToJson()
    {
        var dto = new Dictionary<string, object>
        {
            ["alwaysOpen"] = AlwaysOpen,
            ["days"] = Week.Select((d, i) => (Key: DayKeys[i], Ranges: _days[d].Select(r => r.ToString()).ToArray()))
                .ToDictionary(x => x.Key, x => x.Ranges),
        };
        return JsonSerializer.Serialize(dto);
    }

    public static WeeklyOpeningHours? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("alwaysOpen", out var always) && always.GetBoolean()) return TwentyFourSeven();
            var days = new Dictionary<DayOfWeek, IEnumerable<TimeRange>>();
            if (root.TryGetProperty("days", out var daysEl))
            {
                for (var i = 0; i < 7; i++)
                {
                    if (!daysEl.TryGetProperty(DayKeys[i], out var arr)) continue;
                    var ranges = new List<TimeRange>();
                    foreach (var item in arr.EnumerateArray())
                        if (OpeningHoursParser.TryParseRange(item.GetString() ?? "", out var r)) ranges.Add(r);
                    days[Week[i]] = ranges;
                }
            }
            return FromDays(days);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>
/// Parses the common subset of the OSM "opening_hours" syntax:
/// "24/7", "Mo-Fr 08:00-17:00; Sa 08:00-12:00", "Mo,We 07:30-11:30,13:30-17:00", "Su off", "18:00-02:00",
/// "07:00-21:00" (every day). Holidays (PH/SH), sunrise/sunset, months and open-ended times are not supported:
/// TryParse returns false and only the raw text is shown.
/// </summary>
public static partial class OpeningHoursParser
{
    private static readonly string[] Abbreviations = ["Mo", "Tu", "We", "Th", "Fr", "Sa", "Su"];

    [GeneratedRegex(@"^(?<days>(?:Mo|Tu|We|Th|Fr|Sa|Su|PH)(?:\s*[-,]\s*(?:Mo|Tu|We|Th|Fr|Sa|Su|PH))*)?\s*:?\s*(?<times>.*)$")]
    private static partial Regex RuleRegex();

    [GeneratedRegex(@"^(?<h1>\d{1,2}):(?<m1>\d{2})\s*-\s*(?<h2>\d{1,2}):(?<m2>\d{2})$")]
    private static partial Regex RangeRegex();

    /// <summary>";" or a comma that ends a time list ("Mo-Fr 07:00-18:00, Sa 08:00-12:00"), not "Sa,Su".</summary>
    [GeneratedRegex(@";|(?<=\d|off|closed)\s*,\s*(?=(?:Mo|Tu|We|Th|Fr|Sa|Su|PH)\b)")]
    private static partial Regex RuleSeparator();

    public static bool TryParse(string? text, out WeeklyOpeningHours? hours)
    {
        hours = null;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var normalized = text.Trim().Replace('–', '-').Replace('—', '-');
        if (normalized.Equals("24/7", StringComparison.Ordinal))
        {
            hours = WeeklyOpeningHours.TwentyFourSeven();
            return true;
        }

        var days = WeeklyOpeningHours.Week.ToDictionary(d => d, _ => new List<TimeRange>());
        foreach (var rawRule in RuleSeparator().Split(normalized))
        {
            var rule = rawRule.Trim();
            if (rule.Length == 0) continue;
            var m = RuleRegex().Match(rule);
            if (!m.Success) return false;

            var daySpec = m.Groups["days"].Value;
            var times = m.Groups["times"].Value.Trim();
            var targetDays = ParseDays(daySpec, out var onlyHolidays);
            if (targetDays is null) return false;
            if (onlyHolidays) continue; // "PH off" etc: public holidays are not modelled

            List<TimeRange> ranges = [];
            if (times is "off" or "closed")
            {
                // closed on these days
            }
            else if (times is "24/7" or "00:00-24:00")
            {
                ranges.Add(new TimeRange(TimeOnly.MinValue, TimeOnly.MinValue));
            }
            else
            {
                foreach (var part in times.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                {
                    if (!TryParseRange(part, out var r)) return false;
                    ranges.Add(r);
                }
                if (ranges.Count == 0) return false;
            }
            // Later rules override earlier ones for the days they name (OSM semantics).
            foreach (var d in targetDays) days[d] = [.. ranges];
        }

        hours = WeeklyOpeningHours.FromDays(days.ToDictionary(kv => kv.Key, kv => (IEnumerable<TimeRange>)kv.Value));
        return true;
    }

    public static bool TryParseRange(string text, out TimeRange range)
    {
        range = default;
        var m = RangeRegex().Match(text.Trim());
        if (!m.Success) return false;
        if (!TryTime(m.Groups["h1"].Value, m.Groups["m1"].Value, out var open)) return false;
        if (!TryTime(m.Groups["h2"].Value, m.Groups["m2"].Value, out var close)) return false;
        range = new TimeRange(open, close);
        return true;
    }

    private static bool TryTime(string h, string m, out TimeOnly time)
    {
        time = default;
        var hour = int.Parse(h, CultureInfo.InvariantCulture);
        var minute = int.Parse(m, CultureInfo.InvariantCulture);
        if (minute > 59) return false;
        if (hour == 24 && minute == 0) { time = TimeOnly.MinValue; return true; }
        if (hour > 23) return false;
        time = new TimeOnly(hour, minute);
        return true;
    }

    /// <summary>"Mo-Fr", "Sa,Su", "Fr-Mo" (wraps), "" (= every day). Null when invalid.</summary>
    private static List<DayOfWeek>? ParseDays(string spec, out bool onlyHolidays)
    {
        onlyHolidays = false;
        if (string.IsNullOrWhiteSpace(spec)) return [.. WeeklyOpeningHours.Week];

        var result = new List<DayOfWeek>();
        var sawHoliday = false;
        foreach (var token in spec.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (token == "PH") { sawHoliday = true; continue; }
            var ends = token.Split('-', StringSplitOptions.TrimEntries);
            var from = Array.IndexOf(Abbreviations, ends[0]);
            var to = ends.Length > 1 ? Array.IndexOf(Abbreviations, ends[1]) : from;
            if (from < 0 || to < 0 || ends.Length > 2) return null;
            for (var i = from; ; i = (i + 1) % 7)
            {
                result.Add(WeeklyOpeningHours.Week[i]);
                if (i == to) break;
            }
        }
        onlyHolidays = sawHoliday && result.Count == 0;
        return result.Distinct().ToList();
    }
}
