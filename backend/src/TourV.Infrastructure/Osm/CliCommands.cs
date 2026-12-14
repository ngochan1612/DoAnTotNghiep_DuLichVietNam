using System.Globalization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TourV.Infrastructure.Seed;

namespace TourV.Infrastructure.Osm;

/// <summary>
/// Console commands, run through the API project so they share its configuration:
/// <code>
/// dotnet run --project src/TourV.Api -- fetch-boundaries                 # data/seed/provinces.geojson
/// dotnet run --project src/TourV.Api -- fetch-osm national-attractions   # data/osm/raw/national-attractions.json
/// dotnet run --project src/TourV.Api -- import-osm national-attractions --max-per-province 5
/// dotnet run --project src/TourV.Api -- import-osm hcm-detail --no-wiki
/// dotnet run --project src/TourV.Api -- enrich-photos [--max N] [--dry-run]  # Wikimedia Commons photos for sights without one
/// dotnet run --project src/TourV.Api -- refresh-covers                       # cover photos (official, post, illustration)
/// </code>
/// dotnet run --project src/TourV.Api -- seed-demo --users 200 [--reset]  # Bogus demo data (once; --reset removes it first)
/// dotnet run --project src/TourV.Api -- seed-admin-demo                  # admin demo data: last 6 months, pending queues (idempotent)
/// dotnet run --project src/TourV.Api -- evaluate-recommendations --k 10  # Precision@K of AI01
/// dotnet run --project src/TourV.Api -- evaluate-routes --runs 100       # km saved by ST05
/// dotnet run --project src/TourV.Api -- evaluate-ai --runs 10            # AI02 with the real model
/// dotnet run --project src/TourV.Api -- evaluate-ai-quality [--only itinerary|chat] [--delay 4000] [--out file.md]  # Golden Test Set AI02 + CB01
/// </code>
/// <code>
/// import-osm options: --max-per-province N, --no-wiki (skip Wikidata/Wikipedia), --dry-run.
/// The argument of import-osm is a query name (data/osm/raw/&lt;name&gt;.json) or a file path.
/// </summary>
public static class CliCommands
{
    private static readonly string[] Commands =
        ["import-osm", "fetch-osm", "fetch-boundaries", "enrich-photos", "refresh-covers", "seed-demo", "seed-admin-demo", "evaluate-recommendations", "evaluate-routes", "evaluate-ai", "evaluate-ai-quality"];

    public static bool IsCommand(string[] args) => args.Length > 0 && Commands.Contains(args[0]);

    public static async Task<int> RunAsync(IServiceProvider services, string[] args)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger("TourV.Cli");
        var dataRoot = DataPaths.FindDataRoot(sp.GetRequiredService<IConfiguration>(), sp.GetRequiredService<IHostEnvironment>());
        if (dataRoot is null)
        {
            logger.LogError("Folder 'data' not found (set Seed:DataPath to data/seed)");
            return 2;
        }

        switch (args[0])
        {
            case "fetch-boundaries":
            {
                var simplify = Option(args, "--simplify") ?? "0.004000-0.001000-0.001000";
                return await sp.GetRequiredService<OsmFetcher>().FetchBoundariesAsync(dataRoot, simplify, CancellationToken.None) ? 0 : 1;
            }
            case "fetch-osm":
                if (args.Length < 2) return Usage(logger);
                return await sp.GetRequiredService<OsmFetcher>().FetchOverpassAsync(dataRoot, args[1], CancellationToken.None) ? 0 : 1;
            case "import-osm":
            {
                if (args.Length < 2) return Usage(logger);
                var file = File.Exists(args[1]) ? Path.GetFullPath(args[1]) : Path.Combine(dataRoot, "osm", "raw", args[1] + ".json");
                if (!File.Exists(file))
                {
                    logger.LogError("File not found: {File}", file);
                    return 2;
                }
                var max = Option(args, "--max-per-province") is { } m ? int.Parse(m, CultureInfo.InvariantCulture) : (int?)null;
                var options = new OsmImportOptions(file, max, Enrich: !args.Contains("--no-wiki"), DryRun: args.Contains("--dry-run"));

                await sp.GetRequiredService<DataSeeder>().SeedAsync();
                var r = await sp.GetRequiredService<OsmImporter>().ImportAsync(options, CancellationToken.None);
                logger.LogInformation(
                    "OSM import {File}: read {Read}, mapped {Mapped}, selected {Selected}, created {Created}, updated {Updated}, " +
                    "kept admin edits {Skipped}, without province {NoProvince}, images +{Images}, descriptions +{Descriptions}{DryRun}",
                    Path.GetFileName(file), r.Read, r.Mapped, r.Selected, r.Created, r.Updated, r.SkippedEdited,
                    r.WithoutProvince, r.ImagesAdded, r.DescriptionsAdded, options.DryRun ? " (dry run, nothing saved)" : "");
                if (!options.DryRun) await RefreshCoversAsync(sp, logger);
                return 0;
            }
            case "enrich-photos":
            {
                var max = Option(args, "--max") is { } m ? int.Parse(m, CultureInfo.InvariantCulture) : (int?)null;
                var r = await sp.GetRequiredService<PlacePhotoEnricher>().RunAsync(dataRoot, max, args.Contains("--dry-run"), CancellationToken.None);
                logger.LogInformation("Commons photos: {Candidates} places without photos, {Resolved} looked up, {WithPhotos} found, {Images} images added",
                    r.Candidates, r.Resolved, r.PlacesWithPhotos, r.ImagesAdded);
                if (!args.Contains("--dry-run")) await RefreshCoversAsync(sp, logger);
                return 0;
            }
            case "refresh-covers":
                await RefreshCoversAsync(sp, logger);
                return 0;
            case "seed-demo":
            {
                await sp.GetRequiredService<DataSeeder>().SeedAsync();
                var demo = sp.GetRequiredService<DemoDataSeeder>();
                if (args.Contains("--reset"))
                    Console.WriteLine($"Removed {await demo.ResetAsync(CancellationToken.None)} demo accounts and their data.");
                var users = Option(args, "--users") is { } u ? int.Parse(u, CultureInfo.InvariantCulture) : (int?)null;
                var result = await demo.SeedAsync(users, CancellationToken.None);
                Console.WriteLine(result is null ? "Demo data already present: nothing generated." : $"Demo data generated: {result}");
                Console.WriteLine($"Sample posts: {await sp.GetRequiredService<SampleDataSeeder>().SeedAsync(CancellationToken.None)}");
                Console.WriteLine($"Admin demo data: {await demo.TopUpAdminDemoAsync(CancellationToken.None)}");
                await RefreshCoversAsync(sp, logger);
                return 0;
            }
            case "seed-admin-demo":
            {
                await sp.GetRequiredService<DataSeeder>().SeedAsync();
                var result = await sp.GetRequiredService<DemoDataSeeder>().TopUpAdminDemoAsync(CancellationToken.None);
                Console.WriteLine(result is null ? "No demo accounts: run seed-demo first." : $"Admin demo data added: {result}");
                if (result is not null) await RefreshCoversAsync(sp, logger);
                return 0;
            }
            case "evaluate-recommendations":
            {
                var k = Option(args, "--k") is { } v ? int.Parse(v, CultureInfo.InvariantCulture) : 10;
                Console.WriteLine(await sp.GetRequiredService<EvaluationRunner>().RecommendationsAsync(k, CancellationToken.None));
                return 0;
            }
            case "evaluate-routes":
            {
                var runs = Option(args, "--runs") is { } v ? int.Parse(v, CultureInfo.InvariantCulture) : 100;
                Console.WriteLine(await sp.GetRequiredService<EvaluationRunner>().RoutesAsync(runs, CancellationToken.None));
                return 0;
            }
            case "evaluate-ai":
            {
                var runs = Option(args, "--runs") is { } v ? int.Parse(v, CultureInfo.InvariantCulture) : 10;
                Console.WriteLine(await sp.GetRequiredService<EvaluationRunner>().AiAsync(runs, CancellationToken.None));
                return 0;
            }
            case "evaluate-ai-quality":
            {
                var delay = Option(args, "--delay") is { } d ? int.Parse(d, CultureInfo.InvariantCulture) : 4000;
                var report = await sp.GetRequiredService<AiQualityEvaluator>().RunAsync(Option(args, "--only"), delay, CancellationToken.None);
                Console.WriteLine(report);
                if (Option(args, "--out") is { } outFile) await File.WriteAllTextAsync(outFile, report);
                return 0;
            }
            default:
                return Usage(logger);
        }
    }

    private static async Task RefreshCoversAsync(IServiceProvider sp, ILogger logger)
    {
        var changed = await sp.GetRequiredService<TourV.Application.Places.IPlaceCoverService>().RefreshAllAsync(CancellationToken.None);
        logger.LogInformation("Place covers refreshed: {Changed} changed", changed);
    }

    private static string? Option(string[] args, string name)
    {
        var i = Array.IndexOf(args, name);
        return i > 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    private static int Usage(ILogger logger)
    {
        logger.LogError("Usage: fetch-boundaries [--simplify X-Y-Z] | fetch-osm <query> | " +
                        "import-osm <query|file> [--max-per-province N] [--no-wiki] [--dry-run] | enrich-photos [--max N] [--dry-run] | refresh-covers | " +
                        "seed-demo [--users N] [--reset] | seed-admin-demo | " +
                        "evaluate-recommendations [--k 10] | evaluate-routes [--runs 100] | evaluate-ai [--runs 10] | evaluate-ai-quality [--only itinerary|chat] [--delay 4000] [--out file.md]");
        return 2;
    }
}
