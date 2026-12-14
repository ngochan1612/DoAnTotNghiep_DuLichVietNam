using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using TourV.Application.Abstractions;
using TourV.Application.Common;
using TourV.Domain.Ai;

namespace TourV.Application.Ai;

/// <summary>
/// Per-user limit of AI calls over the last hour, with in-flight reservation: each kind has its own
/// limit and all kinds together share <see cref="AiRequestLog.MaxTotalPerHour"/>.
/// </summary>
public static class AiRateLimit
{
    private sealed class Bucket
    {
        public readonly SemaphoreSlim Gate = new(1, 1);
        public readonly Dictionary<string, int> InFlight = new();
        public int InFlightTotal;
    }

    private static readonly ConcurrentDictionary<Guid, Bucket> Buckets = new();

    private sealed class Lease(Bucket bucket, string kind) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) != 0) return;
            lock (bucket.InFlight)
            {
                bucket.InFlight[kind]--;
                bucket.InFlightTotal--;
            }
        }
    }

    /// <summary>Atomically checks DB usage + in-flight calls and reserves a slot until the caller finishes and logs.</summary>
    public static async Task<IDisposable> AcquireAsync(IAppDbContext db, Guid userId, string kind, TimeProvider clock, CancellationToken ct)
    {
        var bucket = Buckets.GetOrAdd(userId, static _ => new Bucket());
        await bucket.Gate.WaitAsync(ct);
        try
        {
            var since = clock.GetUtcNow().UtcDateTime.AddHours(-1);
            var max = AiRequestLog.LimitPerHour(kind);
            var byKind = await db.AiRequestLogs.Where(l => l.UserId == userId && l.CreatedAt > since)
                .GroupBy(l => l.Kind).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
            var used = byKind.Where(k => k.Key == kind).Sum(k => k.Count);
            var usedTotal = byKind.Sum(k => k.Count);
            lock (bucket.InFlight)
            {
                var inFlight = bucket.InFlight.GetValueOrDefault(kind);
                if (used + inFlight >= max)
                    throw AppException.TooManyRequests("ai_rate_limited", Messages.AiRateLimited(max));
                if (usedTotal + bucket.InFlightTotal >= AiRequestLog.MaxTotalPerHour)
                    throw AppException.TooManyRequests("ai_rate_limited", Messages.AiRateLimited(AiRequestLog.MaxTotalPerHour));
                bucket.InFlight[kind] = inFlight + 1;
                bucket.InFlightTotal++;
            }
            return new Lease(bucket, kind);
        }
        finally
        {
            bucket.Gate.Release();
        }
    }

    public static async Task EnsureAsync(IAppDbContext db, Guid userId, string kind, TimeProvider clock, CancellationToken ct)
    {
        using var _ = await AcquireAsync(db, userId, kind, clock, ct);
    }
}
