using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using TourV.Domain.Common;

namespace TourV.Infrastructure.Osm;

/// <summary>
/// Downloads the OSM data files used by the import (replaces the PowerShell fetch scripts):
/// <list type="bullet">
/// <item>Overpass query data/osm/&lt;name&gt;.overpassql -> data/osm/raw/&lt;name&gt;.json (tries several public servers).</item>
/// <item>Province boundaries: relation ids from data/osm/provinces-tags.json -> simplified polygons from
/// polygons.openstreetmap.fr -> data/seed/provinces.geojson with a "code" property matching provinces.json.</item>
/// </list>
/// Source: © OpenStreetMap contributors (ODbL).
/// </summary>
public sealed class OsmFetcher(HttpClient http, ILogger<OsmFetcher> logger)
{
    private static readonly string[] OverpassServers =
    [
        "https://overpass-api.de/api/interpreter",
        "https://overpass.kumi.systems/api/interpreter",
        "https://maps.mail.ru/osm/tools/overpass/api/interpreter",
    ];

    public async Task<bool> FetchOverpassAsync(string dataRoot, string queryName, CancellationToken ct)
    {
        var queryFile = Path.Combine(dataRoot, "osm", queryName + ".overpassql");
        if (!File.Exists(queryFile))
        {
            logger.LogError("Query not found: {File}", queryFile);
            return false;
        }
        var query = await File.ReadAllTextAsync(queryFile, ct);
        var output = Path.Combine(dataRoot, "osm", "raw", queryName + ".json");
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);

        for (var round = 1; round <= 4; round++)
        {
            foreach (var server in OverpassServers)
            {
                logger.LogInformation("[{Query}] round {Round}: {Server}", queryName, round, server);
                try
                {
                    using var content = new FormUrlEncodedContent([new KeyValuePair<string, string>("data", query)]);
                    using var response = await http.PostAsync(server, content, ct);
                    var body = await response.Content.ReadAsStringAsync(ct);
                    if (!response.IsSuccessStatusCode || !body.Contains("\"elements\"") || body.Contains("runtime error"))
                    {
                        logger.LogWarning("[{Query}] server busy or error ({Status})", queryName, (int)response.StatusCode);
                        continue;
                    }
                    await File.WriteAllTextAsync(output, body, new UTF8Encoding(false), ct);
                    using var doc = JsonDocument.Parse(body);
                    logger.LogInformation("[{Query}] saved {Count} elements to {File}", queryName,
                        doc.RootElement.GetProperty("elements").GetArrayLength(), output);
                    return true;
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
                {
                    logger.LogWarning("[{Query}] {Error}", queryName, ex.Message);
                }
            }
            await Task.Delay(TimeSpan.FromSeconds(30), ct);
        }
        return false;
    }

    public async Task<bool> FetchBoundariesAsync(string dataRoot, string simplify, CancellationToken ct)
    {
        var tagsFile = Path.Combine(dataRoot, "osm", "provinces-tags.json");
        var seedFile = Path.Combine(dataRoot, "seed", "provinces.json");
        var rawDir = Path.Combine(dataRoot, "osm", "raw");
        Directory.CreateDirectory(rawDir);

        var codeByName = new Dictionary<string, string>(StringComparer.Ordinal);
        using (var seed = JsonDocument.Parse(await File.ReadAllTextAsync(seedFile, ct)))
            foreach (var p in seed.RootElement.GetProperty("provinces").EnumerateArray())
                codeByName[NormalizeProvinceName(p.GetProperty("name").GetString()!)] = p.GetProperty("code").GetString()!;

        using var tags = JsonDocument.Parse(await File.ReadAllTextAsync(tagsFile, ct));
        var features = new JsonArray();
        foreach (var rel in tags.RootElement.GetProperty("elements").EnumerateArray())
        {
            var id = rel.GetProperty("id").GetInt64();
            var name = rel.GetProperty("tags").GetProperty("name").GetString()!;
            if (!codeByName.TryGetValue(NormalizeProvinceName(name), out var code))
            {
                logger.LogError("OSM province '{Name}' (relation {Id}) does not match provinces.json", name, id);
                return false;
            }

            var file = Path.Combine(rawDir, $"boundary-{id}.geojson");
            if (!File.Exists(file) || new FileInfo(file).Length < 1000)
            {
                // index.py generates the polygon on the server, get_geojson.py returns it simplified.
                using (await http.GetAsync($"https://polygons.openstreetmap.fr/index.py?id={id}", ct)) { }
                var geojson = await http.GetStringAsync($"https://polygons.openstreetmap.fr/get_geojson.py?id={id}&params={simplify}", ct);
                await File.WriteAllTextAsync(file, geojson, ct);
            }
            var geometry = JsonNode.Parse(await File.ReadAllTextAsync(file, ct));
            features.Add(new JsonObject
            {
                ["type"] = "Feature",
                ["properties"] = new JsonObject { ["code"] = code, ["osmRelationId"] = id },
                ["geometry"] = geometry,
            });
            logger.LogInformation("{Name} -> {Code}", name, code);
        }

        if (features.Count != codeByName.Count)
        {
            logger.LogError("Only {Count}/{Total} provinces matched", features.Count, codeByName.Count);
            return false;
        }
        var collection = new JsonObject
        {
            ["type"] = "FeatureCollection",
            ["attribution"] = "© OpenStreetMap contributors (ODbL)",
            ["features"] = features,
        };
        var output = Path.Combine(dataRoot, "seed", "provinces.geojson");
        await File.WriteAllTextAsync(output, collection.ToJsonString(), new UTF8Encoding(false), ct);
        logger.LogInformation("Saved {File}", output);
        return true;
    }

    /// <summary>"Tỉnh Lào Cai", "Thành phố Huế", "TP. Hồ Chí Minh" -> "lao cai", "hue", "ho chi minh".</summary>
    public static string NormalizeProvinceName(string name)
    {
        var n = TextNormalizer.ForSearch(name);
        foreach (var prefix in new[] { "tinh ", "thanh pho ", "tp. ", "tp " })
            if (n.StartsWith(prefix, StringComparison.Ordinal)) return n[prefix.Length..];
        return n;
    }
}
