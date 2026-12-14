using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TourV.Application.Places;
using TourV.Infrastructure.Osm;

namespace TourV.Infrastructure.Seed;

/// <summary>
/// Reads data/seed/place-illustrations.json once. The photos stay on Wikimedia Commons (linked like the other
/// Commons photos, nothing is downloaded); each one carries its author and licence for the credit line.
/// </summary>
public sealed class PlaceIllustrationCatalog(IConfiguration config, IHostEnvironment env, ILogger<PlaceIllustrationCatalog> logger)
    : IPlaceIllustrationCatalog
{
    public const string FileName = "place-illustrations.json";
    private const int AttributionMaxLength = 200;
    private IReadOnlyList<PlaceIllustration>? items;

    public IReadOnlyList<PlaceIllustration> Items => items ??= Load();

    private IReadOnlyList<PlaceIllustration> Load()
    {
        var dir = DataPaths.FindSeedDirectory(config, env);
        var path = dir is null ? null : Path.Combine(dir, FileName);
        if (path is null || !File.Exists(path))
        {
            logger.LogWarning("{File} not found: places without photos keep the category icon", FileName);
            return [];
        }
        return Parse(File.ReadAllText(path));
    }

    private sealed record Entry(
        string Key,
        List<string> Categories,
        List<string>? Keywords,
        List<string>? UnaccentedKeywords,
        [property: JsonPropertyName("default")] bool IsDefault,
        string File,
        string Author,
        string License);

    private sealed record CatalogFile(List<Entry> Illustrations);

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public static IReadOnlyList<PlaceIllustration> Parse(string json) =>
        (JsonSerializer.Deserialize<CatalogFile>(json, Json)?.Illustrations ?? [])
        .Select(e => new PlaceIllustration(
            e.Key, e.Categories, e.Keywords ?? [], e.UnaccentedKeywords ?? [], e.IsDefault,
            WikiEnricher.CommonsImageUrl(e.File),
            Credit(e.Author, e.License),
            WikiEnricher.CommonsPageUrl(e.File)))
        .ToList();

    /// <summary>"Tayzar44 · CC BY 4.0 · Wikimedia Commons".</summary>
    public static string Credit(string author, string license)
    {
        var credit = $"{author.Trim()} · {license.Trim()} · Wikimedia Commons";
        return credit.Length <= AttributionMaxLength ? credit : credit[..AttributionMaxLength];
    }
}
