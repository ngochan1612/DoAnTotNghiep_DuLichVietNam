namespace TourV.Application.Places;

public sealed record MonthStat(int Month, int CheckIns, double? AverageRating);

/// <summary>Slots of the day used by "thời điểm lý tưởng".</summary>
public static class DaySlots
{
    /// <summary>Night (22:00-05:00), morning (05-11), noon (11-14), afternoon (14-18), evening (18-22).</summary>
    public static readonly string[] Names = ["Sáng", "Trưa", "Chiều", "Tối", "Đêm"];

    public static int Of(int hour) => hour switch
    {
        >= 5 and < 11 => 0,
        >= 11 and < 14 => 1,
        >= 14 and < 18 => 2,
        >= 18 and < 22 => 3,
        _ => 4,
    };
}

/// <summary>DayOfWeek: 1 = Monday ... 7 = Sunday; Counts has one value per slot of DaySlots.</summary>
public sealed record WeekdayStat(int DayOfWeek, IReadOnlyList<int> Counts);

public sealed record IdealTimeDto(
    bool EnoughData,
    int TotalCheckIns,
    int MinCheckIns,
    IReadOnlyList<MonthStat> ByMonth,
    IReadOnlyList<WeekdayStat> ByWeekday,
    IReadOnlyList<string> SlotNames,
    IReadOnlyList<int> BestMonths,
    int? BusiestDayOfWeek,
    int? BusiestSlot,
    int? QuietestDayOfWeek);

/// <summary>
/// "Thời điểm lý tưởng": check-ins and average rating per month, check-ins per day of week × slot.
/// Shown only with at least 20 check-ins, otherwise "Chưa đủ dữ liệu".
/// </summary>
public static class IdealTimeCalculator
{
    public const int MinCheckIns = 20;

    /// <param name="checkInsLocal">Check-in times in Vietnam local time.</param>
    /// <param name="reviews">Month of each review (local) and its rating.</param>
    public static IdealTimeDto Compute(IReadOnlyCollection<DateTime> checkInsLocal, IReadOnlyCollection<(int Month, int Rating)> reviews)
    {
        var total = checkInsLocal.Count;
        if (total < MinCheckIns)
            return new IdealTimeDto(false, total, MinCheckIns, [], [], DaySlots.Names, [], null, null, null);

        var byMonth = Enumerable.Range(1, 12).Select(m =>
        {
            var ratings = reviews.Where(r => r.Month == m).Select(r => r.Rating).ToList();
            return new MonthStat(m, checkInsLocal.Count(c => c.Month == m), ratings.Count == 0 ? null : Math.Round(ratings.Average(), 2));
        }).ToList();

        var byWeekday = Enumerable.Range(1, 7).Select(d => new WeekdayStat(d,
            Enumerable.Range(0, DaySlots.Names.Length)
                .Select(s => checkInsLocal.Count(c => IsoDay(c.DayOfWeek) == d && DaySlots.Of(c.Hour) == s)).ToList())).ToList();

        // Best months: most visited, then best rated (rating only breaks ties).
        var bestMonths = byMonth.Where(m => m.CheckIns > 0)
            .OrderByDescending(m => m.CheckIns).ThenByDescending(m => m.AverageRating ?? 0).ThenBy(m => m.Month)
            .Take(3).Select(m => m.Month).ToList();
        var dayTotals = byWeekday.Select(w => (w.DayOfWeek, Total: w.Counts.Sum())).ToList();
        var busiestDay = dayTotals.OrderByDescending(d => d.Total).ThenBy(d => d.DayOfWeek).First().DayOfWeek;
        var quietestDay = dayTotals.OrderBy(d => d.Total).ThenBy(d => d.DayOfWeek).First().DayOfWeek;
        var busiestSlot = Enumerable.Range(0, DaySlots.Names.Length)
            .OrderByDescending(s => byWeekday.Sum(w => w.Counts[s])).ThenBy(s => s).First();

        return new IdealTimeDto(true, total, MinCheckIns, byMonth, byWeekday, DaySlots.Names, bestMonths, busiestDay, busiestSlot, quietestDay);
    }

    private static int IsoDay(DayOfWeek d) => d == DayOfWeek.Sunday ? 7 : (int)d;
}
