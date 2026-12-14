using TourV.Domain.Common;
using TourV.Domain.Places;

namespace TourV.Application.Itineraries;

/// <summary>A place to visit during one day.</summary>
public sealed record RouteStop(Guid Id, string Name, double Latitude, double Longitude, int StayMinutes, WeeklyOpeningHours? Hours);

public sealed record RouteRequest(
    IReadOnlyList<RouteStop> Stops,
    /// <summary>Vietnam local time when the day starts (e.g. 2026-12-01 08:00).</summary>
    DateTime StartTime,
    double? StartLatitude = null,
    double? StartLongitude = null,
    /// <summary>Cost of waiting for an opening, in km per hour (0 = waiting is free, as in ST05).</summary>
    double WaitKmPerHour = 0);

/// <summary>Planned visit of one stop in the optimised order.</summary>
public sealed record ScheduledStop(Guid Id, string Name, DateTime Arrival, DateTime Departure, double TravelKm, int WaitMinutes, bool OpeningHoursOk);

public sealed record RouteResult(
    IReadOnlyList<Guid> Order,
    IReadOnlyList<ScheduledStop> Schedule,
    double KmBefore,
    double KmAfter,
    IReadOnlyList<string> Warnings,
    string Method)
{
    public double KmSaved => Math.Round(KmBefore - KmAfter, 2);
    public double SavedPercent => KmBefore <= 0 ? 0 : Math.Round(100 * (KmBefore - KmAfter) / KmBefore, 1);
}

/// <summary>
/// ST05: optimises the visiting order of one day, without calling a routing API.
/// Distance = Haversine × 1.3 (road factor), speed 25 km/h.
/// ≤ 8 stops: every permutation is evaluated. More: nearest neighbour then 2-opt.
/// Opening hours: arriving before opening means waiting; a stop that cannot be visited for its whole stay while
/// open is a violation with a heavy penalty. When no order is valid, the best one is returned with warnings.
/// </summary>
public static class RouteOptimizer
{
    public const double RoadFactor = 1.3;
    public const double SpeedKmh = 25;
    public const int DefaultStayMinutes = 60;
    public const int BruteForceLimit = 8;
    /// <summary>Penalty of one opening-hours violation, in km (heavier than any realistic detour in a day).</summary>
    public const double ViolationPenaltyKm = 10_000;

    public static double RoadKm(double lat1, double lng1, double lat2, double lng2) =>
        Geo.HaversineMeters(lat1, lng1, lat2, lng2) / 1000 * RoadFactor;

    public static RouteResult Optimize(RouteRequest request)
    {
        var stops = request.Stops;
        if (stops.Count == 0) return new RouteResult([], [], 0, 0, [], "none");

        var hasStart = request.StartLatitude is not null && request.StartLongitude is not null;
        var n = stops.Count;
        // Node n = start point (when given).
        var km = new double[n + 1, n + 1];
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < n; j++)
                km[i, j] = i == j ? 0 : RoadKm(stops[i].Latitude, stops[i].Longitude, stops[j].Latitude, stops[j].Longitude);
            if (hasStart)
            {
                km[n, i] = RoadKm(request.StartLatitude!.Value, request.StartLongitude!.Value, stops[i].Latitude, stops[i].Longitude);
                km[i, n] = km[n, i];
            }
        }

        var original = Enumerable.Range(0, n).ToArray();
        int[] best;
        string method;
        if (n <= BruteForceLimit)
        {
            best = BruteForce(n, order => Cost(order, stops, km, hasStart, request.StartTime, request.WaitKmPerHour));
            method = "brute-force";
        }
        else
        {
            best = TwoOpt(NearestNeighbour(n, km, hasStart), order => Cost(order, stops, km, hasStart, request.StartTime, request.WaitKmPerHour));
            method = "nearest-neighbour+2-opt";
        }

        // Never return something worse than the user's own order.
        if (Cost(original, stops, km, hasStart, request.StartTime, request.WaitKmPerHour)
            <= Cost(best, stops, km, hasStart, request.StartTime, request.WaitKmPerHour))
            best = original;

        var schedule = Simulate(best, stops, km, hasStart, request.StartTime);
        var warnings = schedule.Where(s => !s.OpeningHoursOk)
            .Select(s => $"{s.Name}: không thể tham quan trọn {stops.First(x => x.Id == s.Id).StayMinutes} phút trong giờ mở cửa với lịch này.")
            .ToList();
        return new RouteResult(best.Select(i => stops[i].Id).ToList(), schedule,
            Math.Round(PathKm(original, km, hasStart, n), 2), Math.Round(PathKm(best, km, hasStart, n), 2), warnings, method);
    }

    private static double PathKm(int[] order, double[,] km, bool hasStart, int startNode)
    {
        if (order.Length == 0) return 0;
        var total = hasStart ? km[startNode, order[0]] : 0;
        for (var i = 1; i < order.Length; i++) total += km[order[i - 1], order[i]];
        return total;
    }

    private static double Cost(int[] order, IReadOnlyList<RouteStop> stops, double[,] km, bool hasStart, DateTime start,
        double waitKmPerHour)
    {
        var violations = 0;
        var time = start;
        var prev = hasStart ? stops.Count : -1;
        var total = 0.0;
        foreach (var i in order)
        {
            var leg = prev < 0 ? 0 : km[prev, i];
            total += leg;
            var (arrive, wait, ok) = Visit(stops[i], time.AddHours(leg / SpeedKmh));
            if (!ok) violations++;
            total += wait / 60.0 * waitKmPerHour;
            time = arrive.AddMinutes(Stay(stops[i]));
            prev = i;
        }
        return total + violations * ViolationPenaltyKm;
    }

    private static IReadOnlyList<ScheduledStop> Simulate(int[] order, IReadOnlyList<RouteStop> stops, double[,] km, bool hasStart, DateTime start)
    {
        var list = new List<ScheduledStop>();
        var time = start;
        var prev = hasStart ? stops.Count : -1;
        foreach (var i in order)
        {
            var leg = prev < 0 ? 0 : km[prev, i];
            var reach = time.AddHours(leg / SpeedKmh);
            var (arrive, wait, ok) = Visit(stops[i], reach);
            var depart = arrive.AddMinutes(Stay(stops[i]));
            list.Add(new ScheduledStop(stops[i].Id, stops[i].Name, RoundToMinute(arrive), RoundToMinute(depart), Math.Round(leg, 2), wait, ok));
            time = depart;
            prev = i;
        }
        return list;
    }

    /// <summary>Arrival (after waiting for opening if needed), wait minutes, and whether the whole stay is within opening hours.</summary>
    private static (DateTime Arrive, int Wait, bool Ok) Visit(RouteStop stop, DateTime reach)
    {
        var stay = TimeSpan.FromMinutes(Stay(stop));
        if (stop.Hours is null || stop.Hours.AlwaysOpen) return (reach, 0, true);
        if (stop.Hours.IsOpenDuring(reach, stay)) return (reach, 0, true);

        // Wait for the next opening of the same day if the stay then fits.
        var day = reach.Date;
        foreach (var range in stop.Hours.For(reach.DayOfWeek).OrderBy(r => r.Open))
        {
            var open = day + range.Open.ToTimeSpan();
            if (open <= reach) continue;
            if (stop.Hours.IsOpenDuring(open, stay)) return (open, (int)Math.Round((open - reach).TotalMinutes), true);
        }
        return (reach, 0, false);
    }

    private static int Stay(RouteStop s) => s.StayMinutes > 0 ? s.StayMinutes : DefaultStayMinutes;

    private static DateTime RoundToMinute(DateTime t) => new(t.Ticks - t.Ticks % TimeSpan.TicksPerMinute, t.Kind);

    /// <summary>Heap's algorithm over all n! orders (n ≤ 8: at most 40 320).</summary>
    private static int[] BruteForce(int n, Func<int[], double> cost)
    {
        var a = Enumerable.Range(0, n).ToArray();
        var best = (int[])a.Clone();
        var bestCost = cost(a);
        var c = new int[n];
        var i = 0;
        while (i < n)
        {
            if (c[i] < i)
            {
                if (i % 2 == 0) (a[0], a[i]) = (a[i], a[0]);
                else (a[c[i]], a[i]) = (a[i], a[c[i]]);
                var current = cost(a);
                if (current < bestCost - 1e-9)
                {
                    bestCost = current;
                    best = (int[])a.Clone();
                }
                c[i]++;
                i = 0;
            }
            else
            {
                c[i] = 0;
                i++;
            }
        }
        return best;
    }

    private static int[] NearestNeighbour(int n, double[,] km, bool hasStart)
    {
        var visited = new bool[n];
        var order = new List<int>(n);
        var current = hasStart ? n : 0;
        if (!hasStart)
        {
            order.Add(0);
            visited[0] = true;
        }
        while (order.Count < n)
        {
            var next = -1;
            for (var j = 0; j < n; j++)
                if (!visited[j] && (next < 0 || km[current, j] < km[current, next])) next = j;
            visited[next] = true;
            order.Add(next);
            current = next;
        }
        return order.ToArray();
    }

    /// <summary>2-opt on an open path: reverse segments while the cost improves.</summary>
    private static int[] TwoOpt(int[] order, Func<int[], double> cost)
    {
        var best = (int[])order.Clone();
        var bestCost = cost(best);
        bool improved;
        var guard = 0;
        do
        {
            improved = false;
            for (var i = 0; i < best.Length - 1; i++)
            {
                for (var k = i + 1; k < best.Length; k++)
                {
                    var candidate = (int[])best.Clone();
                    Array.Reverse(candidate, i, k - i + 1);
                    var c = cost(candidate);
                    if (c < bestCost - 1e-9)
                    {
                        best = candidate;
                        bestCost = c;
                        improved = true;
                    }
                }
            }
        } while (improved && ++guard < 100);
        return best;
    }
}
