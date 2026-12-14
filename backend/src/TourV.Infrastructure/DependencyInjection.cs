using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TourV.Application.Abstractions;
using TourV.Domain.Users;
using TourV.Infrastructure.Email;
using TourV.Infrastructure.Identity;
using TourV.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using TourV.Application.Ai;
using TourV.Infrastructure.Llm;
using TourV.Infrastructure.Media;
using TourV.Infrastructure.Notifications;
using TourV.Infrastructure.Osm;
using TourV.Infrastructure.Seed;
using TourV.Infrastructure.Weather;
using TourV.Application.Places;

namespace TourV.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        services.AddSingleton(TimeProvider.System);

        // Configuration is read lazily (from the service provider) so tests can override it.
        services.AddDbContext<AppDbContext>((sp, o) =>
        {
            var connection = sp.GetRequiredService<IConfiguration>().GetConnectionString("Default")
                ?? throw new InvalidOperationException("ConnectionStrings:Default is not configured.");
            o.UseSqlServer(connection, sql => sql.UseNetTopologySuite());
        });
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());

        services.AddOptions<JwtOptions>().Bind(config.GetSection(JwtOptions.Section));
        services.AddSingleton<IJwtTokenService, JwtTokenService>();

        services.AddOptions<SmtpOptions>().Bind(config.GetSection(SmtpOptions.Section));
        services.AddSingleton<LogEmailSender>();
        services.AddSingleton<SmtpEmailSender>();
        services.AddSingleton<IEmailSender>(sp =>
            string.IsNullOrWhiteSpace(sp.GetRequiredService<IConfiguration>()[$"{SmtpOptions.Section}:Host"])
                ? sp.GetRequiredService<LogEmailSender>()
                : sp.GetRequiredService<SmtpEmailSender>());

        services.AddScoped<DataSeeder>();
        services.AddScoped<DemoDataSeeder>();
        services.AddScoped<SampleDataSeeder>();
        // Illustrations for places without photos (data/seed/place-illustrations.json, chốt 04/12/2026).
        services.AddSingleton<TourV.Application.Places.IPlaceIllustrationCatalog, PlaceIllustrationCatalog>();
        // Default reference prices by kind of place, filled in by the project owner (chốt 09/12/2026).
        services.AddSingleton<TourV.Application.Places.IDefaultPriceTable, DefaultPriceCatalog>();
        services.AddScoped<EvaluationRunner>();
        services.AddScoped<AiQualityEvaluator>();

        // Media (XH01): Cloudinary when configured, otherwise a local folder on drive E (development).
        services.AddOptions<MediaOptions>().Bind(config.GetSection(MediaOptions.Section));
        services.AddOptions<CloudinaryOptions>().Bind(config.GetSection(CloudinaryOptions.Section));
        services.AddSingleton<LocalMediaStorage>();
        services.AddSingleton<CloudinaryMediaStorage>();
        services.AddSingleton<IMediaStorage>(sp =>
            sp.GetRequiredService<IOptions<CloudinaryOptions>>().Value.IsConfigured
                ? sp.GetRequiredService<CloudinaryMediaStorage>()
                : sp.GetRequiredService<LocalMediaStorage>());

        // Notifications (XH07): FCM push; the API replaces the realtime notifier with its SignalR hub.
        services.AddSingleton<IPushSender, FcmPushSender>();
        services.TryAddSingleton<IRealtimeNotifier, NoRealtimeNotifier>();
        services.TryAddSingleton<TourV.Application.Safety.ISosRealtime, TourV.Infrastructure.Jobs.NoSosRealtime>();
        services.AddSingleton<IGoogleTokenValidator, GoogleTokenValidator>();

        // AI02, AI03, CB01: Gemini through its OpenAI-compatible API (Llm:*). Prompts are files.
        services.AddOptions<LlmOptions>().Bind(config.GetSection(LlmOptions.Section));
        services.AddSingleton<ILlmClient, OpenAiLlmClient>();
        services.AddSingleton<IPromptStore, FilePromptStore>();

        // OSM import (console command) and Wikidata/Wikipedia enrichment
        services.AddScoped<OsmImporter>();
        services.AddScoped<OsmJobs>();
        services.AddScoped<OsmAdminService>();
        services.AddHttpClient<OsmFetcher>(c =>
        {
            c.DefaultRequestHeaders.UserAgent.ParseAdd(WikiEnricher.UserAgent);
            c.Timeout = TimeSpan.FromMinutes(15);
        });
        services.AddHttpClient<WikiEnricher>(c =>
        {
            c.DefaultRequestHeaders.UserAgent.ParseAdd(WikiEnricher.UserAgent);
            c.Timeout = TimeSpan.FromSeconds(30);
        });
        // Photos of places from Wikimedia Commons (console command enrich-photos)
        services.AddScoped<PlacePhotoEnricher>();
        services.AddHttpClient<CommonsPhotoFinder>(c =>
        {
            c.DefaultRequestHeaders.UserAgent.ParseAdd(WikiEnricher.UserAgent);
            c.Timeout = TimeSpan.FromSeconds(30);
        });

        // Weather (DD03): OpenWeather 5 day / 3 hour forecast
        services.AddOptions<OpenWeatherOptions>().Bind(config.GetSection(OpenWeatherOptions.Section));
        services.AddHttpClient<IWeatherClient, OpenWeatherClient>(c => c.Timeout = TimeSpan.FromSeconds(10));
        return services;
    }

    /// <summary>ASP.NET Core Identity on top of AppDbContext. The admin site adds a sign-in manager on top.</summary>
    public static IdentityBuilder AddTourVIdentity(this IServiceCollection services) =>
        services.AddIdentityCore<User>(o =>
            {
                o.User.RequireUniqueEmail = true;
                // Same rule as PasswordRules: >= 8 characters, letters and digits.
                o.Password.RequiredLength = 8;
                o.Password.RequireDigit = true;
                o.Password.RequireLowercase = false;
                o.Password.RequireUppercase = false;
                o.Password.RequireNonAlphanumeric = false;
                o.Lockout.MaxFailedAccessAttempts = 5;
                o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
                o.Lockout.AllowedForNewUsers = true;
            })
            .AddRoles<Role>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders(); // password reset tokens (TK03)
}
