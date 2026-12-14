using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Scalar.AspNetCore;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.FileProviders;
using TourV.Api.Hubs;
using TourV.Api.Infrastructure;
using TourV.Application;
using TourV.Application.Abstractions;
using TourV.Application.Common;
using TourV.Infrastructure;
using TourV.Infrastructure.Identity;
using TourV.Infrastructure.Jobs;
using TourV.Infrastructure.Osm;
using TourV.Infrastructure.Seed;
using System.Text.Json;
using System.Text.Json.Serialization;

// Console commands (e.g. "import-osm <file>") run with the same services, then exit.
var isCli = CliCommands.IsCommand(args);
var builder = WebApplication.CreateBuilder(isCli ? [] : args);
if (isCli)
{
    // Keep the console output of commands readable.
    builder.Logging.AddFilter("Microsoft", LogLevel.Warning).AddFilter("System.Net.Http", LogLevel.Warning);
}

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddTourVIdentity();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<JwtOptions>>((o, jwt) =>
    {
        o.MapInboundClaims = false;
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwt.Value.Issuer,
            ValidAudience = jwt.Value.Audience,
            IssuerSigningKey = JwtTokenService.CreateSigningKey(jwt.Value),
            NameClaimType = TourVClaims.Name,
            RoleClaimType = TourVClaims.Role,
            ClockSkew = TimeSpan.FromSeconds(30),
        };
        // SignalR over WebSockets cannot send headers: the token comes in the query string for hubs only.
        o.Events = new JwtBearerEvents
        {
            OnMessageReceived = ctx =>
            {
                var token = ctx.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(token) && ctx.HttpContext.Request.Path.StartsWithSegments("/hubs")) ctx.Token = token;
                return Task.CompletedTask;
            },
        };
    });

// XH07 realtime notifications (SignalR) replaces the no-op notifier registered by Infrastructure.
builder.Services.AddSignalR()
    .AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));
builder.Services.AddSingleton<IUserIdProvider, SubUserIdProvider>();
builder.Services.AddSingleton<IRealtimeNotifier, SignalRNotifier>();
builder.Services.AddSingleton<TourV.Application.Safety.ISosRealtime, SignalRSosRealtime>();
// AT02 background jobs (Hangfire on SQL Server): reminder after 3 minutes, end after 60 minutes.
builder.Services.AddTourVJobs(builder.Configuration, runServer: !isCli);

// [Authorize] by default; endpoints open to guests use [AllowAnonymous].
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

builder.Services.AddControllers(o => o.Filters.Add<ValidationFilter>())
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));
builder.Services.Configure<ApiBehaviorOptions>(o =>
    o.InvalidModelStateResponseFactory = ctx =>
    {
        var errors = ctx.ModelState.Where(e => e.Value?.Errors.Count > 0)
            .ToDictionary(e => e.Key, e => e.Value!.Errors.Select(_ => Messages.ValidationFailed).Distinct().ToArray());
        var problem = new ProblemDetails { Status = 400, Title = Messages.ValidationFailed };
        problem.Extensions["code"] = "validation_failed";
        problem.Extensions["errors"] = errors;
        return new BadRequestObjectResult(problem);
    });

builder.Services.AddProblemDetails(o => o.CustomizeProblemDetails = ctx =>
{
    // Empty 401/403 from the auth middleware get a Vietnamese title too.
    if (ctx.ProblemDetails.Extensions.ContainsKey("code")) return;
    (ctx.ProblemDetails.Title, var code) = ctx.ProblemDetails.Status switch
    {
        401 => (Messages.NotAuthenticated, "not_authenticated"),
        403 => (Messages.NoPermission, "forbidden"),
        _ => (ctx.ProblemDetails.Title, (string?)null),
    };
    if (code is not null) ctx.ProblemDetails.Extensions["code"] = code;
});
builder.Services.AddExceptionHandler<AppExceptionHandler>();
builder.Services.AddOpenApi();

var app = builder.Build();

if (isCli)
{
    Environment.ExitCode = await CliCommands.RunAsync(app.Services, args);
    return;
}

if (app.Configuration.GetValue("Seed:RunOnStartup", true))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<DataSeeder>().SeedAsync();
    // On/off flag for the Bogus demo data (Seed:Demo:Enabled); generated only once.
    if (DemoDataSeeder.Options(app.Configuration).Enabled)
        await scope.ServiceProvider.GetRequiredService<DemoDataSeeder>().SeedAsync(null, CancellationToken.None);
    // Admin demo data (QT01 charts of the last 6 months, pending queues): tops up only what is missing, needs demo accounts.
    if (DemoDataSeeder.Options(app.Configuration).TopUpAdmin)
        await scope.ServiceProvider.GetRequiredService<DemoDataSeeder>().TopUpAdminDemoAsync(CancellationToken.None);
    // Hand-written sample users and posts with Commons photos (data/seed/sample-posts.json, Seed:Samples:Enabled).
    if (SampleDataSeeder.Enabled(app.Configuration))
        await scope.ServiceProvider.GetRequiredService<SampleDataSeeder>().SeedAsync(CancellationToken.None);
    // Cover photos: official photo, else newest public post photo, else a labelled illustration (chốt 04/12/2026).
    await scope.ServiceProvider.GetRequiredService<TourV.Application.Places.IPlaceCoverService>().RefreshAllAsync(CancellationToken.None);
}

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.MapScalarApiReference().AllowAnonymous(); // http://localhost:5000/scalar
}
else
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

// Uploaded images in development (no Cloudinary): /media/... from Media:LocalPath or portable LocalAppData fallback.
var mediaPath = app.Configuration["Media:LocalPath"] ?? TourV.Infrastructure.Media.MediaOptions.DefaultLocalPath;
Directory.CreateDirectory(mediaPath);
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(mediaPath),
    RequestPath = "/media",
    OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = "public, max-age=604800",
});

app.UseAuthentication();
// A request that sends an expired or invalid access token gets 401 even on endpoints open to guests: otherwise the
// app would silently be treated as a guest (feed, stats, place detail) and never refresh its token.
// /api/v1/auth (login, refresh...) and the SignalR hubs keep their own handling.
app.Use(async (ctx, next) =>
{
    var sendsToken = ctx.Request.Headers.Authorization.ToString().StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase);
    if (sendsToken && ctx.User.Identity?.IsAuthenticated != true
        && !ctx.Request.Path.StartsWithSegments("/api/v1/auth") && !ctx.Request.Path.StartsWithSegments("/hubs"))
    {
        ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
        ctx.Response.Headers.WWWAuthenticate = "Bearer error=\"invalid_token\"";
        await ctx.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = StatusCodes.Status401Unauthorized, Title = Messages.SessionExpired, Extensions = { ["code"] = "session_expired" },
        }, (JsonSerializerOptions?)null, "application/problem+json");
        return;
    }
    await next();
});
app.UseAuthorization();
app.MapControllers();
app.MapHub<NotificationHub>("/hubs/notifications");
app.MapHub<SosHub>("/hubs/sos");
if (HangfireSetup.IsEnabled(app.Configuration)) HangfireSetup.RegisterRecurringJobs(app.Services);

app.Run();

public partial class Program;
