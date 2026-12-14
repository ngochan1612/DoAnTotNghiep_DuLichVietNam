using TourV.Application.Itineraries;
using TourV.Domain.Common;
using TourV.Domain.Places;

namespace TourV.Application.Ai;

/// <summary>AI02 trip purpose (chốt 05/12/2026): decides the daily mix of place kinds. Mixed when the user picks none.</summary>
public enum TripPurpose { Mixed = 0, Sightseeing = 1, Food = 2, Nature = 3, Culture = 4 }

/// <summary>
/// The daily mix of a purpose: each place category belongs to one group, and each group has a number of places per day.
/// Groups of one purpose never overlap. Categories outside every group (lodging, emergency) are not proposed.
/// </summary>
public sealed class TripMix
{
    private readonly Dictionary<string, string> _groupOf;

    private TripMix(TripPurpose purpose, Dictionary<string, string[]> groups, IReadOnlyDictionary<string, int> perDay)
    {
        Purpose = purpose;
        PerDay = perDay;
        _groupOf = groups.SelectMany(g => g.Value.Select(c => (Category: c, Group: g.Key))).ToDictionary(x => x.Category, x => x.Group);
    }

    public TripPurpose Purpose { get; }

    /// <summary>Places of each group in one day (sums to the places per day).</summary>
    public IReadOnlyDictionary<string, int> PerDay { get; }

    /// <summary>Group of a category code, null when the purpose does not propose it.</summary>
    public string? GroupOf(string categoryCode) => _groupOf.GetValueOrDefault(categoryCode);

    /// <summary>Category codes of a group.</summary>
    public IReadOnlyList<string> CategoriesOf(string group) => _groupOf.Where(x => x.Value == group).Select(x => x.Key).ToList();

    public const string Sight = "sight", Food = "food", Cafe = "cafe", Nature = "nature", Culture = "culture";

    /// <summary>
    /// Group slots in priority order: the first <c>placesPerDay</c> slots make a day (4 by default, 3 to 5 for the
    /// evaluation tool's pace). Food purpose: 2 meals, 1 sight, 1 café; nature: 2 nature places, 1 meal, 1 café; …
    /// </summary>
    public static TripMix For(TripPurpose? purpose, int placesPerDay)
    {
        var p = purpose ?? TripPurpose.Mixed;
        string[] allSights = ["sightseeing", "culture-history", "nature"];
        var (groups, slots) = p switch
        {
            TripPurpose.Nature => (new Dictionary<string, string[]>
            {
                [Nature] = ["nature"], [Sight] = ["sightseeing", "culture-history"], [Food] = ["food"], [Cafe] = ["cafe"],
            }, new[] { Nature, Food, Nature, Cafe, Sight }),
            TripPurpose.Culture => (new Dictionary<string, string[]>
            {
                [Culture] = ["culture-history"], [Sight] = ["sightseeing", "nature"], [Food] = ["food"], [Cafe] = ["cafe"],
            }, new[] { Culture, Food, Culture, Sight, Cafe }),
            _ => (new Dictionary<string, string[]> { [Sight] = allSights, [Food] = ["food"], [Cafe] = ["cafe"] }, p switch
            {
                TripPurpose.Sightseeing => new[] { Sight, Sight, Food, Sight, Cafe },
                TripPurpose.Food => new[] { Food, Sight, Food, Cafe, Sight },
                _ => new[] { Sight, Food, Sight, Cafe, Sight },
            }),
        };
        var count = Math.Clamp(placesPerDay, 1, slots.Length);
        var perDay = slots.Take(count).GroupBy(s => s).ToDictionary(g => g.Key, g => g.Count());
        return new TripMix(p, groups, perDay);
    }

    /// <summary>
    /// Candidate list for the prompt: for every group about 1.5 times the places the trip needs (best AI01 rank first), then
    /// the rest of the ranking; places of categories outside the mix are left out. Keeps the ranking order.
    /// </summary>
    public IReadOnlyList<Guid> Compose(IReadOnlyList<(Guid Id, string Category)> ranked, int days, int total)
    {
        var wanted = PerDay.ToDictionary(g => g.Key, g => (int)Math.Ceiling(g.Value * days * 1.5) + 1);
        // Long trips: the list cannot hold 1.5 times every group, so each group gets its share of the list (at least what it needs).
        if (wanted.Values.Sum() > total)
            wanted = PerDay.ToDictionary(g => g.Key, g => Math.Max(g.Value * days, total * g.Value / PerDay.Values.Sum()));
        var chosen = new HashSet<Guid>();
        foreach (var (group, count) in wanted)
            foreach (var c in ranked.Where(r => GroupOf(r.Category) == group).Take(count)) chosen.Add(c.Id);
        foreach (var c in ranked.Where(r => GroupOf(r.Category) is not null))
        {
            if (chosen.Count >= total) break;
            chosen.Add(c.Id);
        }
        // When a group has many places the list may be longer than asked: the lowest ranked go.
        return ranked.Where(r => chosen.Contains(r.Id)).Take(total).Select(r => r.Id).ToList();
    }
}

/// <summary>Vietnamese wording of the purpose and the daily mix for the prompt.</summary>
public static class TripMixText
{
    public static string Purpose(TripPurpose purpose) => purpose switch
    {
        TripPurpose.Sightseeing => "Tham quan, khám phá",
        TripPurpose.Food => "Ẩm thực",
        TripPurpose.Nature => "Thiên nhiên, nghỉ dưỡng",
        TripPurpose.Culture => "Văn hóa, lịch sử",
        _ => "Kết hợp tham quan và ăn uống",
    };

    private static string Group(string group) => group switch
    {
        TripMix.Food => "quán ăn",
        TripMix.Cafe => "quán cà phê",
        TripMix.Nature => "điểm thiên nhiên",
        TripMix.Culture => "điểm văn hóa – lịch sử",
        _ => "điểm tham quan",
    };

    /// <summary>"2 điểm tham quan, 1 quán ăn, 1 quán cà phê".</summary>
    public static string DayPlan(TripMix mix) => string.Join(", ", mix.PerDay.Select(g => $"{g.Value} {Group(g.Key)}"));
}

/// <summary>
/// AI02 trip area: a day plan should not cross a whole province (since 2025 a province can span 200 km). Without a specific
/// place, the centre is where the best ranked places are densest; the trip keeps places within a radius that grows with
/// the number of days. Places named by the user are always kept, and also count as centres.
/// </summary>
public static class TripArea
{
    /// <summary>Neighbourhood used to measure density (km).</summary>
    public const double DensityKm = 10;

    /// <summary>15 km for one day, 30 km for two or three days, 50 km for longer trips.</summary>
    public static double RadiusKm(int days) => days <= 1 ? 15 : days <= 3 ? 30 : 50;

    /// <summary>The ranked place (among the first 40) with the most good places around it; better ranked places weigh more.</summary>
    public static (double Lat, double Lng)? DensestCentre(IReadOnlyList<(double Lat, double Lng)> ranked)
    {
        if (ranked.Count == 0) return null;
        var weights = ranked.Select((_, i) => 1.0 / (1 + i / 20.0)).ToList();
        var best = 0;
        var bestScore = double.MinValue;
        for (var i = 0; i < Math.Min(40, ranked.Count); i++)
        {
            var score = 0.0;
            for (var j = 0; j < ranked.Count; j++)
                if (Geo.HaversineMeters(ranked[i].Lat, ranked[i].Lng, ranked[j].Lat, ranked[j].Lng) <= DensityKm * 1000) score += weights[j];
            if (score > bestScore + 1e-9)
            {
                bestScore = score;
                best = i;
            }
        }
        return ranked[best];
    }

    /// <summary>
    /// OSM sometimes maps the exhibits of one museum as separate attractions at the same spot ("MiG-21", "UH-1"...): of the
    /// places selected by <paramref name="applies"/> that are closer than <paramref name="meters"/>, only the best ranked stays.
    /// </summary>
    public static IReadOnlyList<T> DropNearDuplicates<T>(IReadOnlyList<T> ranked, Func<T, (double Lat, double Lng)> where, Func<T, bool> applies,
        double meters = 150)
    {
        var kept = new List<T>();
        foreach (var x in ranked)
        {
            if (applies(x))
            {
                var p = where(x);
                if (kept.Where(applies).Any(k => Geo.HaversineMeters(where(k).Lat, where(k).Lng, p.Lat, p.Lng) < meters)) continue;
            }
            kept.Add(x);
        }
        return kept;
    }

    /// <summary>
    /// Keeps the ranked places within the radius of a centre. If fewer than <paramref name="needed"/> remain, the radius grows
    /// (×1.5 each time, up to 4 times) before giving up and returning what the largest radius holds.
    /// </summary>
    public static IReadOnlyList<T> Within<T>(IReadOnlyList<T> ranked, Func<T, (double Lat, double Lng)> where,
        IReadOnlyList<(double Lat, double Lng)> centres, double radiusKm, int needed)
    {
        if (centres.Count == 0) return ranked;
        IReadOnlyList<T> kept = ranked;
        var r = radiusKm;
        for (var step = 0; step <= 4; step++, r *= 1.5)
        {
            var limit = r * 1000;
            kept = ranked.Where(x =>
            {
                var p = where(x);
                return centres.Any(c => Geo.HaversineMeters(c.Lat, c.Lng, p.Lat, p.Lng) <= limit);
            }).ToList();
            if (kept.Count >= needed) break;
        }
        return kept;
    }
}

/// <summary>A place of the draft for <see cref="DayPlanner"/>: code in the prompt, position, mix group, day asked by the user.</summary>
public sealed record PlanPlace(string Code, double Lat, double Lng, string? Group, int? FixedDay = null);

/// <summary>
/// AI02 day grouping "theo bản đồ": the model picks the places, the backend decides which day each goes to, so that one day
/// stays in one area and keeps the purpose's mix. Places with a day asked by the user (note, specific place) stay there.
/// A capacity-bounded k-means: seeds, greedy assignment by distance to the day centre plus a penalty for a group already
/// full that day, new centres, until nothing moves. Free days are then numbered so that consecutive days are close.
/// </summary>
public static class DayPlanner
{
    /// <summary>Cost of one place over the group's daily count, in km (a city day prefers the mix, a far area prefers the map).</summary>
    public const double MixPenaltyKm = 6;

    public static IReadOnlyList<IReadOnlyList<string>> Regroup(IReadOnlyList<PlanPlace> places, int days, TripMix mix)
    {
        if (days <= 1) return [places.Select(p => p.Code).ToList()];
        var fixedPlaces = places.Where(p => p.FixedDay is >= 1 && p.FixedDay <= days).ToList();
        var free = places.Except(fixedPlaces).ToList();
        var capacity = (int)Math.Ceiling(places.Count / (double)days);

        // Seeds: centre of the places a day already has; other days start on the free place farthest from every seed.
        var centres = new (double Lat, double Lng)?[days];
        for (var d = 0; d < days; d++)
        {
            var mine = fixedPlaces.Where(p => p.FixedDay == d + 1).ToList();
            if (mine.Count > 0) centres[d] = Centre(mine);
        }
        foreach (var d in Enumerable.Range(0, days).Where(d => centres[d] is null).ToList())
        {
            var seeds = centres.OfType<(double Lat, double Lng)>().ToList();
            var pick = seeds.Count == 0
                ? free.FirstOrDefault()
                : free.Where(p => seeds.All(s => s != (p.Lat, p.Lng)))
                    .MaxBy(p => seeds.Min(s => Geo.HaversineMeters(s.Lat, s.Lng, p.Lat, p.Lng)));
            if (pick is not null) centres[d] = (pick.Lat, pick.Lng);
        }

        int[] assigned = [];
        for (var round = 0; round < 20; round++)
        {
            var next = Improve(fixedPlaces, free, Assign(fixedPlaces, free, days, capacity, centres, mix), days, capacity, centres, mix);
            if (next.SequenceEqual(assigned)) break;
            assigned = next;
            for (var d = 0; d < days; d++)
            {
                var mine = fixedPlaces.Where(p => p.FixedDay == d + 1).Concat(free.Where((_, i) => assigned[i] == d)).ToList();
                if (mine.Count > 0) centres[d] = Centre(mine);
            }
        }

        var groups = Enumerable.Range(0, days)
            .Select(d => fixedPlaces.Where(p => p.FixedDay == d + 1).Concat(free.Where((_, i) => assigned[i] == d)).ToList())
            .ToList();
        return NumberDays(groups, fixedPlaces.Select(p => p.FixedDay!.Value - 1).ToHashSet())
            .Select(g => (IReadOnlyList<string>)g.Select(p => p.Code).ToList()).ToList();
    }

    /// <summary>Greedy: the cheapest (place, day) pair first, among days with room.</summary>
    private static int[] Assign(List<PlanPlace> fixedPlaces, List<PlanPlace> free, int days, int capacity,
        (double Lat, double Lng)?[] centres, TripMix mix)
    {
        var size = new int[days];
        var groupCount = Enumerable.Range(0, days).Select(_ => new Dictionary<string, int>()).ToArray();
        foreach (var p in fixedPlaces)
        {
            size[p.FixedDay!.Value - 1]++;
            if (p.Group is not null) groupCount[p.FixedDay.Value - 1][p.Group] = groupCount[p.FixedDay.Value - 1].GetValueOrDefault(p.Group) + 1;
        }
        var result = Enumerable.Repeat(-1, free.Count).ToArray();
        for (var placed = 0; placed < free.Count; placed++)
        {
            var best = (Place: -1, Day: -1, Cost: double.MaxValue);
            for (var i = 0; i < free.Count; i++)
            {
                if (result[i] >= 0) continue;
                for (var d = 0; d < days; d++)
                {
                    // A day over capacity takes more only when every day is full (fixed places can exceed it).
                    if (size[d] >= capacity && size.Any(s => s < capacity)) continue;
                    var c = centres[d];
                    var km = c is { } centre ? Geo.HaversineMeters(centre.Lat, centre.Lng, free[i].Lat, free[i].Lng) / 1000 : 0;
                    var g = free[i].Group;
                    var over = g is null ? 0 : Math.Max(0, groupCount[d].GetValueOrDefault(g) + 1 - mix.PerDay.GetValueOrDefault(g));
                    var cost = km + over * MixPenaltyKm;
                    if (cost < best.Cost - 1e-9) best = (i, d, cost);
                }
            }
            result[best.Place] = best.Day;
            size[best.Day]++;
            if (free[best.Place].Group is { } group) groupCount[best.Day][group] = groupCount[best.Day].GetValueOrDefault(group) + 1;
        }
        return result;
    }

    /// <summary>
    /// The greedy assignment can be forced into a bad last choice (three restaurants on the last day with room). Moves and
    /// swaps between days are tried while they lower the total: km to the day centres plus the mix penalties.
    /// </summary>
    private static int[] Improve(List<PlanPlace> fixedPlaces, List<PlanPlace> free, int[] assigned, int days, int capacity,
        (double Lat, double Lng)?[] centres, TripMix mix)
    {
        var a = (int[])assigned.Clone();
        double Km(int i, int d) => centres[d] is { } c ? Geo.HaversineMeters(c.Lat, c.Lng, free[i].Lat, free[i].Lng) / 1000 : 0;
        double Cost()
        {
            var total = 0.0;
            for (var i = 0; i < free.Count; i++) total += Km(i, a[i]);
            for (var d = 0; d < days; d++)
            {
                var day = d;
                var groups = fixedPlaces.Where(p => p.FixedDay == day + 1).Select(p => p.Group)
                    .Concat(free.Where((_, i) => a[i] == day).Select(p => p.Group)).OfType<string>();
                total += groups.GroupBy(g => g).Sum(g => Math.Max(0, g.Count() - mix.PerDay.GetValueOrDefault(g.Key))) * MixPenaltyKm;
            }
            return total;
        }
        int Size(int d) => fixedPlaces.Count(p => p.FixedDay == d + 1) + a.Count(x => x == d);

        var best = Cost();
        for (var pass = 0; pass < 50; pass++)
        {
            var improved = false;
            for (var i = 0; i < free.Count; i++)
            {
                for (var d = 0; d < days; d++)
                {
                    if (d == a[i] || Size(d) >= capacity) continue;
                    var from = a[i];
                    a[i] = d;
                    var c = Cost();
                    if (c < best - 1e-9) { best = c; improved = true; }
                    else a[i] = from;
                }
                for (var j = i + 1; j < free.Count; j++)
                {
                    if (a[i] == a[j]) continue;
                    (a[i], a[j]) = (a[j], a[i]);
                    var c = Cost();
                    if (c < best - 1e-9) { best = c; improved = true; }
                    else (a[i], a[j]) = (a[j], a[i]);
                }
            }
            if (!improved) break;
        }
        return a;
    }

    /// <summary>Days asked by the user keep their number; the other groups take the free numbers so that consecutive days are close.</summary>
    private static List<List<PlanPlace>> NumberDays(List<List<PlanPlace>> groups, HashSet<int> fixedDays)
    {
        var freeDays = Enumerable.Range(0, groups.Count).Where(d => !fixedDays.Contains(d)).ToArray();
        if (freeDays.Length <= 1) return groups;
        var centre = groups.Select(g => g.Count == 0 ? ((double Lat, double Lng)?)null : Centre(g)).ToArray();
        int[]? bestOrder = null;
        var bestKm = double.MaxValue;
        foreach (var perm in Permutations(freeDays))
        {
            var order = Enumerable.Range(0, groups.Count).ToArray();
            for (var k = 0; k < freeDays.Length; k++) order[freeDays[k]] = perm[k];
            var km = 0.0;
            for (var d = 0; d + 1 < order.Length; d++)
                if (centre[order[d]] is { } a && centre[order[d + 1]] is { } b) km += Geo.HaversineMeters(a.Lat, a.Lng, b.Lat, b.Lng);
            if (km < bestKm - 1e-6)
            {
                bestKm = km;
                bestOrder = order;
            }
        }
        return bestOrder!.Select(i => groups[i]).ToList();
    }

    private static IEnumerable<int[]> Permutations(int[] items)
    {
        if (items.Length <= 1)
        {
            yield return items;
            yield break;
        }
        for (var i = 0; i < items.Length; i++)
            foreach (var rest in Permutations(items.Where((_, k) => k != i).ToArray()))
                yield return [items[i], .. rest];
    }

    /// <summary>
    /// The purpose's mix for the whole trip: of each group, only as many places as the days need are kept (the model's order
    /// decides which); places the user asked for always stay. <see cref="Fill"/> then completes with the missing kinds.
    /// </summary>
    public static IReadOnlyList<PlanPlace> Trim(IReadOnlyList<PlanPlace> places, int days, TripMix mix, IReadOnlySet<string> keep)
    {
        var left = mix.PerDay.ToDictionary(g => g.Key, g => g.Value * days);
        foreach (var p in places.Where(p => keep.Contains(p.Code) && p.Group is not null)) left[p.Group!] = left.GetValueOrDefault(p.Group!) - 1;
        var kept = new List<PlanPlace>();
        foreach (var p in places)
        {
            if (keep.Contains(p.Code) || p.Group is null) kept.Add(p);
            else if (left.GetValueOrDefault(p.Group) > 0)
            {
                left[p.Group]--;
                kept.Add(p);
            }
        }
        return kept;
    }

    /// <summary>
    /// Completes each day up to <paramref name="placesPerDay"/> with unused candidates: the one closest to the day's places,
    /// with the same penalty for a group already full that day (an empty day takes the best ranked one).
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<string>> Fill(IReadOnlyList<IReadOnlyList<string>> days, IReadOnlyList<PlanPlace> ranked,
        int placesPerDay, TripMix mix)
    {
        var where = ranked.ToDictionary(p => p.Code, StringComparer.OrdinalIgnoreCase);
        var used = days.SelectMany(d => d).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var spare = ranked.Where(p => !used.Contains(p.Code)).ToList();
        var result = new List<IReadOnlyList<string>>();
        foreach (var day in days)
        {
            var items = day.ToList();
            while (items.Count < placesPerDay && spare.Count > 0)
            {
                var mine = items.Select(c => where[c]).ToList();
                var next = mine.Count == 0
                    ? spare[0]
                    : spare.MinBy(s =>
                    {
                        var centre = Centre(mine);
                        var km = Geo.HaversineMeters(centre.Lat, centre.Lng, s.Lat, s.Lng) / 1000;
                        var have = s.Group is null ? 0 : mine.Count(m => m.Group == s.Group);
                        var over = s.Group is null ? 1 : Math.Max(0, have + 1 - mix.PerDay.GetValueOrDefault(s.Group));
                        return km + over * MixPenaltyKm;
                    })!;
                spare.Remove(next);
                items.Add(next.Code);
            }
            result.Add(items);
        }
        return result;
    }

    private static (double Lat, double Lng) Centre(IReadOnlyCollection<PlanPlace> places) =>
        (places.Average(p => p.Lat), places.Average(p => p.Lng));
}

/// <summary>
/// AI02: a restaurant is planned at lunch (10:30–14:00) or dinner (17:00–21:00), within its own opening hours. If the place
/// is never open at meal times (a breakfast stall), its own hours are kept.
/// </summary>
public static class MealTimes
{
    public static readonly TimeRange[] Windows = [new(new TimeOnly(10, 30), new TimeOnly(14, 0)), new(new TimeOnly(17, 0), new TimeOnly(21, 0))];

    public static readonly TimeRange Lunch = Windows[0], Dinner = Windows[1];

    /// <summary>
    /// Orders one day, restaurants at lunch or dinner time. With two restaurants, one is for lunch and the other for dinner
    /// (both ways are tried, the one with less road and waiting wins); only if neither fits their opening hours do both
    /// keep the lunch-or-dinner windows.
    /// </summary>
    public static RouteResult PlanDay(IReadOnlyList<RouteStop> stops, IReadOnlyList<bool> isFood, DateTime start, double waitKmPerHour)
    {
        RouteResult Plan(IReadOnlyList<RouteStop> v) => RouteOptimizer.Optimize(new RouteRequest(v, start, WaitKmPerHour: waitKmPerHour));
        double Cost(RouteResult r) => r.KmAfter + r.Schedule.Sum(s => s.WaitMinutes) / 60.0 * waitKmPerHour;

        var anyMeal = Plan(stops.Select((s, i) => isFood[i] ? s with { Hours = Restrict(s.Hours) } : s).ToList());
        var meals = Enumerable.Range(0, stops.Count).Where(i => isFood[i]).ToList();
        if (meals.Count != 2) return anyMeal;
        var split = new[] { (meals[0], meals[1]), (meals[1], meals[0]) }
            .Select(m => Plan(stops.Select((s, i) => i == m.Item1 ? s with { Hours = Restrict(s.Hours, [Lunch]) }
                : i == m.Item2 ? s with { Hours = Restrict(s.Hours, [Dinner]) } : s).ToList()))
            .OrderBy(r => r.Warnings.Count).ThenBy(Cost).First();
        return split.Warnings.Count <= anyMeal.Warnings.Count ? split : anyMeal;
    }

    public static WeeklyOpeningHours? Restrict(WeeklyOpeningHours? hours) => Restrict(hours, Windows);

    /// <summary>Opening hours cut to the given meal windows; the place's own hours when it is never open then.</summary>
    public static WeeklyOpeningHours? Restrict(WeeklyOpeningHours? hours, IReadOnlyList<TimeRange> windows)
    {
        var days = new Dictionary<DayOfWeek, IEnumerable<TimeRange>>();
        foreach (var day in WeeklyOpeningHours.Week)
        {
            var ranges = new List<TimeRange>();
            foreach (var w in windows)
            {
                // 15-minute steps: open runs inside the window become ranges.
                TimeOnly? start = null;
                for (var t = w.Open; t <= w.Close; t = t.AddMinutes(15))
                {
                    var open = t < w.Close && (hours is null || hours.IsOpenAt(day, t));
                    if (open && start is null) start = t;
                    if (!open && start is { } s)
                    {
                        ranges.Add(new TimeRange(s, t));
                        start = null;
                    }
                    if (t == w.Close) break;
                }
            }
            days[day] = ranges;
        }
        return days.Values.All(r => !r.Any()) ? hours : WeeklyOpeningHours.FromDays(days);
    }
}
