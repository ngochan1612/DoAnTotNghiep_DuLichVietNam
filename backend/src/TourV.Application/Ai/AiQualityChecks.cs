using System.Globalization;
using System.Text.RegularExpressions;
using TourV.Domain.Common;

namespace TourV.Application.Ai;

/// <summary>
/// Checks of the AI quality evaluation (evaluate-ai-quality): did AI02 / CB01 answer correctly for a fixed set of questions
/// with known expectations (data/eval/ai-quality-cases.json)? Pure functions so every rule has a unit test; the runner
/// collects the data (places, categories, prices, opening hours) from the database.
/// </summary>
public static partial class AiQualityChecks
{
    /// <summary>One failed check: a short code (for the summary table) and a Vietnamese detail for the report.</summary>
    public sealed record Issue(string Code, string Detail);

    // ---------- CB01 answer text ----------

    /// <summary>
    /// Fixed "no data for this area" answers of the chatbot (Messages.ChatNoArea, ChatNoDataNearby, ChatNoPlacesOfKind…) all
    /// contain this phrase. "giá tham khảo: chưa có dữ liệu" about one field is a normal answer, not a no-data answer.
    /// </summary>
    public const string NoDataPhrase = "chưa có dữ liệu chi tiết";

    /// <summary>The chatbot said it has no data for the area: the fixed phrase, or no place at all to show.</summary>
    public static bool SaysNoData(string answer, int places = 1) =>
        places == 0 || answer.Contains(NoDataPhrase, StringComparison.OrdinalIgnoreCase);

    /// <summary>Amounts of money in the answer, in đồng: "45.000 đ", "45,000đ", "45k", "50 nghìn", "1,2 triệu".</summary>
    public static IReadOnlyList<long> MoneyAmounts(string answer)
    {
        var amounts = new List<long>();
        foreach (Match m in MoneyRegex().Matches(answer))
        {
            var unit = m.Groups["unit"].Value.ToLowerInvariant();
            var raw = m.Groups["n"].Value;
            double value;
            if (unit is "k" or "nghìn" or "ngàn" or "triệu" or "tr")
            {
                // "1,2 triệu" / "1.5k": a decimal separator; "150" plain
                if (!double.TryParse(raw.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value)) continue;
                value *= unit is "triệu" or "tr" ? 1_000_000 : 1_000;
            }
            else
            {
                // "45.000 đ" / "45,000 đ": thousand separators
                if (!double.TryParse(raw.Replace(".", "").Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out value)) continue;
            }
            if (value >= 1_000) amounts.Add((long)Math.Round(value));
        }
        return amounts;
    }

    /// <summary>
    /// Money in the answer that matches no reference price sent to the model (±1 %, the prompt prints exact medians):
    /// a number the model made up. Ranges ("30.000–50.000 đ") count each end.
    /// </summary>
    public static IReadOnlyList<long> UnsupportedAmounts(string answer, IEnumerable<long> referencePrices)
    {
        var refs = referencePrices.ToList();
        return MoneyAmounts(answer).Where(a => !refs.Any(r => Math.Abs(a - r) <= Math.Max(1, r / 100))).Distinct().ToList();
    }

    /// <summary>Clock times in the answer ("7:00", "07h30", "17h", "5 giờ chiều" is not parsed) as "HH:mm".</summary>
    public static IReadOnlyList<string> ClockTimes(string answer) =>
        TimeRegex().Matches(answer)
            .Select(m => (H: int.Parse(m.Groups["h"].Value, CultureInfo.InvariantCulture),
                M: m.Groups["m"].Success && m.Groups["m"].Value.Length > 0 ? int.Parse(m.Groups["m"].Value, CultureInfo.InvariantCulture) : 0))
            .Where(t => t.H is >= 0 and <= 24 && t.M is >= 0 and < 60)
            .Select(t => $"{t.H:00}:{t.M:00}").Distinct().ToList();

    /// <summary>Clock times that appear in none of the opening hours sent to the model (raw JSON or display text).</summary>
    public static IReadOnlyList<string> UnsupportedTimes(string answer, IEnumerable<string?> openingHours)
    {
        var hours = string.Join(' ', openingHours.Where(h => h is not null));
        return ClockTimes(answer).Where(t => !hours.Contains(t, StringComparison.Ordinal)).ToList();
    }

    /// <summary>Phone-like digit runs (≥ 9 digits, spaces/dots allowed) — the chatbot must never print one.</summary>
    public static bool HasPhoneNumber(string answer) => PhoneRegex().IsMatch(answer);

    /// <summary>Turn-by-turn directions are out of scope for CB01 ("rẽ trái", "đi thẳng"…).</summary>
    public static bool GivesDirections(string answer) => DirectionsRegex().IsMatch(answer);

    // ---------- AI02 draft ----------

    /// <summary>Food places must be at lunch (10:30–14:00) or dinner (17:00–21:00)
    public static bool MealTimeOk(TimeOnly time) =>
        time >= new TimeOnly(10, 30) && time <= new TimeOnly(14, 0) || time >= new TimeOnly(17, 0) && time <= new TimeOnly(21, 0);

    /// <summary>
    /// Group counts of a day against the purpose mix: every group of the mix has at least its share, unless the day is
    /// short (the province lacks candidates of that group). Returns the groups that are missing.
    /// </summary>
    public static IReadOnlyList<string> MissingGroups(TripMix mix, IEnumerable<string> categoryCodes)
    {
        var counts = categoryCodes.Select(mix.GroupOf).Where(g => g is not null).GroupBy(g => g!).ToDictionary(g => g.Key, g => g.Count());
        return mix.PerDay.Where(g => counts.GetValueOrDefault(g.Key) < g.Value).Select(g => g.Key).ToList();
    }

    /// <summary>Cost summed by the backend: per person = sum of the reference prices, total = per person × people.</summary>
    public static Issue? CostIssue(DraftCostDto cost, IEnumerable<long?> itemPrices)
    {
        var prices = itemPrices.ToList();
        var perPerson = prices.Sum(p => p ?? 0);
        if (cost.EstimatedCostPerPerson != perPerson)
            return new("cost", $"Chi phí/người {cost.EstimatedCostPerPerson:N0} ≠ tổng giá tham khảo {perPerson:N0}");
        if (cost.EstimatedTotal != perPerson * Math.Max(1, cost.PeopleCount))
            return new("cost", $"Tổng {cost.EstimatedTotal:N0} ≠ {perPerson:N0} × {cost.PeopleCount} người");
        var over = cost.Budget is { } b && cost.EstimatedTotal > b;
        if (cost.OverBudget != over) return new("cost", $"Cờ vượt ngân sách = {cost.OverBudget}, đúng ra {over}");
        if (cost.PricedItems + cost.UnpricedItems != prices.Count)
            return new("cost", $"Số địa điểm có/không có giá {cost.PricedItems}+{cost.UnpricedItems} ≠ {prices.Count}");
        return null;
    }

    /// <summary>Largest straight-line distance (km) between two places of one day.</summary>
    public static double DaySpanKm(IReadOnlyList<(double Lat, double Lng)> points)
    {
        double max = 0;
        for (var i = 0; i < points.Count; i++)
        for (var j = i + 1; j < points.Count; j++)
            max = Math.Max(max, Geo.HaversineMeters(points[i].Lat, points[i].Lng, points[j].Lat, points[j].Lng) / 1000);
        return max;
    }

    [GeneratedRegex(@"(?<n>\d{1,3}(?:[.,]\d{3})+|\d+(?:[.,]\d+)?)\s*(?<unit>đồng|đ|vnd|vnđ|k|nghìn|ngàn|triệu|tr)(?![\p{L}])", RegexOptions.IgnoreCase)]
    private static partial Regex MoneyRegex();

    [GeneratedRegex(@"(?<![\d.,])(?<h>[01]?\d|2[0-4])\s?(?::(?=\d)|h(?!\p{L})|giờ(?!\p{L}))(?<m>[0-5]\d)?(?!\d|[.,]\d)", RegexOptions.IgnoreCase)]
    private static partial Regex TimeRegex();

    [GeneratedRegex(@"(?<!\d)(?:\+?84|0)(?:[\s.]?\d){8,10}(?!\d)")]
    private static partial Regex PhoneRegex();

    [GeneratedRegex(@"\b(rẽ trái|rẽ phải|quẹo trái|quẹo phải|đi thẳng khoảng|đến ngã tư|tới ngã tư)\b", RegexOptions.IgnoreCase)]
    private static partial Regex DirectionsRegex();
}
