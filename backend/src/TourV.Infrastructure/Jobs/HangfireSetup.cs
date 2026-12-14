using Hangfire;
using Hangfire.SqlServer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TourV.Application.Safety;

namespace TourV.Infrastructure.Jobs;

/// <summary>Schedules the SOS jobs in Hangfire (stored in SQL Server, schema "hangfire").</summary>
public sealed class HangfireSosScheduler(IBackgroundJobClient client) : ISosJobScheduler
{
    public void ScheduleReminder(Guid eventId, TimeSpan delay) =>
        client.Schedule<SosJobs>(j => j.RemindAsync(eventId, CancellationToken.None), delay < TimeSpan.Zero ? TimeSpan.Zero : delay);

    public void ScheduleExpiry(Guid eventId, DateTime expiresAtUtc) =>
        client.Schedule<SosJobs>(j => j.ExpireAsync(eventId, CancellationToken.None), new DateTimeOffset(expiresAtUtc, TimeSpan.Zero));
}

/// <summary>Used when Hangfire is disabled (integration tests call SosJobs directly).</summary>
public sealed class NoSosScheduler : ISosJobScheduler
{
    public void ScheduleReminder(Guid eventId, TimeSpan delay) { }
    public void ScheduleExpiry(Guid eventId, DateTime expiresAtUtc) { }
}

/// <summary>Used by the admin site (no /hubs/sos there).</summary>
public sealed class NoSosRealtime : ISosRealtime
{
    public Task SendAsync(IReadOnlyCollection<Guid> userIds, SosUpdate update, CancellationToken ct) => Task.CompletedTask;
}

public static class HangfireSetup
{
    public const string Section = "Hangfire";

    public static bool IsEnabled(IConfiguration config) => config.GetValue($"{Section}:Enabled", true);

    /// <summary>Hangfire storage + server + the SOS scheduler. Disabled with Hangfire:Enabled=false.</summary>
    public static IServiceCollection AddTourVJobs(this IServiceCollection services, IConfiguration config, bool runServer)
    {
        services.AddScoped<SosJobs>();
        if (!IsEnabled(config))
        {
            services.AddSingleton<ISosJobScheduler, NoSosScheduler>();
            return services;
        }
        services.AddHangfire((sp, c) => c
            .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
            .UseSimpleAssemblyNameTypeSerializer()
            .UseRecommendedSerializerSettings()
            .UseSqlServerStorage(sp.GetRequiredService<IConfiguration>().GetConnectionString("Default"),
                new SqlServerStorageOptions { SchemaName = "hangfire", PrepareSchemaIfNecessary = true }));
        if (runServer) services.AddHangfireServer(o => o.WorkerCount = 2);
        services.AddSingleton<ISosJobScheduler, HangfireSosScheduler>();
        return services;
    }

    /// <summary>
    /// Safety net: every 5 minutes, end open SOS events past their 60 minutes.
    /// MU05: every day at 07:00 Vietnam time (00:00 UTC), tell followers that their season has started.
    /// </summary>
    public static void RegisterRecurringJobs(IServiceProvider services)
    {
        var manager = services.GetRequiredService<IRecurringJobManager>();
        manager.AddOrUpdate<SosJobs>("sos-expire-stale", j => j.ExpireStaleAsync(CancellationToken.None), "*/5 * * * *");
        // AT04: safety timers past their time (reminder, then alert after the grace period)
        manager.AddOrUpdate<SafetyTimerJobs>("safety-timers", j => j.ProcessAsync(CancellationToken.None), "* * * * *");
        manager.AddOrUpdate<TourV.Application.Seasons.ISeasonService>("season-starts",
            s => s.NotifySeasonStartsAsync(CancellationToken.None), "0 0 * * *");
        // Safety net for place covers (each change already refreshes the places it touches).
        manager.AddOrUpdate<TourV.Application.Places.IPlaceCoverService>("place-covers",
            s => s.RefreshAllAsync(CancellationToken.None), "30 19 * * *"); // 02:30 Vietnam time
    }
}
