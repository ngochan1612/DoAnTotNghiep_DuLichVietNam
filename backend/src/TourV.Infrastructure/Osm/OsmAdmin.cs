using System.Text.Json;
using Hangfire;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TourV.Infrastructure.Seed;

namespace TourV.Infrastructure.Osm;

/// <summary>QT06: an Overpass query of data/osm, its downloaded file and the last fetch/import run.</summary>
public sealed record OsmDataset(string Name, bool HasQuery, DateTime? DownloadedAt, long? SizeBytes, OsmRunStatus? LastRun);

/// <summary>Result of the last fetch or import started from the admin site (stored next to the data file).</summary>
public sealed record OsmRunStatus(string Kind, DateTime StartedAt, DateTime? FinishedAt, bool? Success, string? Message, OsmImportResult? Result,
    bool DryRun);

public sealed record OsmImportRequest(string Name, int? MaxPerProvince, bool Enrich, bool DryRun);

/// <summary>
/// QT06 (P2): OSM data from the admin site. The work is long (Overpass download, Wikipedia enrichment), so it runs as a
/// Hangfire job in the API process; the admin page shows the last result. The import is idempotent (OsmId), places edited
/// by an admin are kept.
/// </summary>
public sealed class OsmAdminService(IConfiguration config, IHostEnvironment env, IBackgroundJobClient? jobs = null)
{
    private IBackgroundJobClient Jobs => jobs ?? throw new InvalidOperationException("OSM background jobs require Hangfire:Enabled=true.");
    private string DataRoot => DataPaths.FindDataRoot(config, env) ?? throw new InvalidOperationException("Folder 'data' not found (Seed:DataPath)");

    /// <summary>Province boundaries are fetched by the "fetch-boundaries" command (GeoJSON per province), not imported as places.</summary>
    private const string BoundariesQuery = "provinces-boundaries";

    public static bool IsValidName(string name) => name.Length is > 0 and <= 60 && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');

    public IReadOnlyList<OsmDataset> List()
    {
        var osm = Path.Combine(DataRoot, "osm");
        var raw = Path.Combine(osm, "raw");
        var names = Directory.EnumerateFiles(osm, "*.overpassql").Select(Path.GetFileNameWithoutExtension)
            .Concat(Directory.Exists(raw) ? Directory.EnumerateFiles(raw, "*.json").Where(f => !f.EndsWith(".status.json")).Select(Path.GetFileNameWithoutExtension) : [])
            .OfType<string>().Where(n => IsValidName(n) && n != BoundariesQuery).Distinct().Order();
        return names.Select(n =>
        {
            var file = new FileInfo(Path.Combine(raw, n + ".json"));
            return new OsmDataset(n, File.Exists(Path.Combine(osm, n + ".overpassql")), file.Exists ? file.LastWriteTimeUtc : null,
                file.Exists ? file.Length : null, OsmJobs.ReadStatus(raw, n));
        }).ToList();
    }

    public void StartFetch(string name)
    {
        if (!IsValidName(name) || name == BoundariesQuery || !File.Exists(Path.Combine(DataRoot, "osm", name + ".overpassql")))
            throw new ArgumentException("Unknown query", nameof(name));
        Jobs.Enqueue<OsmJobs>(j => j.FetchAsync(name, CancellationToken.None));
    }

    public void StartImport(OsmImportRequest request)
    {
        if (!IsValidName(request.Name) || !File.Exists(Path.Combine(DataRoot, "osm", "raw", request.Name + ".json")))
            throw new ArgumentException("Unknown file", nameof(request));
        Jobs.Enqueue<OsmJobs>(j => j.ImportAsync(request.Name, request.MaxPerProvince, request.Enrich, request.DryRun, CancellationToken.None));
    }
}

/// <summary>QT06 Hangfire jobs (run in the API process). Each run writes data/osm/raw/&lt;name&gt;.status.json.</summary>
public sealed class OsmJobs(IConfiguration config, IHostEnvironment env, OsmFetcher fetcher, OsmImporter importer, DataSeeder seeder,
    TourV.Application.Places.IPlaceCoverService covers, ILogger<OsmJobs> logger)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private string Raw
    {
        get
        {
            var dir = Path.Combine(DataPaths.FindDataRoot(config, env)!, "osm", "raw");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    [AutomaticRetry(Attempts = 0)]
    [DisableConcurrentExecution(timeoutInSeconds: 600)]
    public async Task FetchAsync(string name, CancellationToken ct)
    {
        var status = new OsmRunStatus("fetch", DateTime.UtcNow, null, null, null, null, false);
        WriteStatus(Raw, name, status);
        try
        {
            var ok = await fetcher.FetchOverpassAsync(Path.GetDirectoryName(Path.GetDirectoryName(Raw))!, name, ct);
            WriteStatus(Raw, name, status with { FinishedAt = DateTime.UtcNow, Success = ok, Message = ok ? null : "Overpass không trả dữ liệu (xem log)." });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "OSM fetch {Name} failed", name);
            WriteStatus(Raw, name, status with { FinishedAt = DateTime.UtcNow, Success = false, Message = ex.Message });
        }
    }

    [AutomaticRetry(Attempts = 0)]
    [DisableConcurrentExecution(timeoutInSeconds: 600)]
    public async Task ImportAsync(string name, int? maxPerProvince, bool enrich, bool dryRun, CancellationToken ct)
    {
        var status = new OsmRunStatus("import", DateTime.UtcNow, null, null, null, null, dryRun);
        WriteStatus(Raw, name, status);
        try
        {
            await seeder.SeedAsync(ct);
            var result = await importer.ImportAsync(new OsmImportOptions(Path.Combine(Raw, name + ".json"), maxPerProvince, enrich, dryRun), ct);
            if (!dryRun) await covers.RefreshAllAsync(ct); // new places get their illustration, renamed ones may change
            WriteStatus(Raw, name, status with { FinishedAt = DateTime.UtcNow, Success = true, Result = result });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "OSM import {Name} failed", name);
            WriteStatus(Raw, name, status with { FinishedAt = DateTime.UtcNow, Success = false, Message = ex.Message });
        }
    }

    internal static void WriteStatus(string raw, string name, OsmRunStatus status) =>
        File.WriteAllText(Path.Combine(raw, name + ".status.json"), JsonSerializer.Serialize(status, Json));

    public static OsmRunStatus? ReadStatus(string raw, string name)
    {
        var path = Path.Combine(raw, name + ".status.json");
        if (!File.Exists(path)) return null;
        try
        {
            return JsonSerializer.Deserialize<OsmRunStatus>(File.ReadAllText(path), Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
