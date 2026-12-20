using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TourV.Application.Places;

namespace TourV.Infrastructure.Seed;

/// <summary>
/// Reads data/seed/default-reference-prices.json once (chốt 09/12/2026). The project owner fills in the price ranges
/// and their source; rows with an empty or invalid price are skipped, so nothing is shown until they are filled in.
/// </summary>
public sealed class DefaultPriceCatalog(IConfiguration config, IHostEnvironment env, ILogger<DefaultPriceCatalog> logger)
    : IDefaultPriceTable
{
    public const string FileName = "default-reference-prices.json";
    private IReadOnlyList<DefaultPriceRange>? items;

    public IReadOnlyList<DefaultPriceRange> Items => items ??= Load();

    private IReadOnlyList<DefaultPriceRange> Load()
    {
        var dir = DataPaths.FindSeedDirectory(config, env);
        var path = dir is null ? null : Path.Combine(dir, FileName);
        if (path is null || !File.Exists(path))
        {
            logger.LogWarning("{File} not found: no default reference prices", FileName);
            return [];
        }
        var list = Parse(File.ReadAllText(path));
        logger.LogInformation("{Count} default reference prices loaded from {File}", list.Count, FileName);
        return list;
    }

    private sealed record Entry(string? Group, long? Min, long? Max, string? Unit, string? Source, string? SourceUrl, DateOnly? VerifiedAt);

    private sealed record CatalogFile(List<Entry>? Prices);

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    public static IReadOnlyList<DefaultPriceRange> Parse(string json) =>
        (JsonSerializer.Deserialize<CatalogFile>(json, Json)?.Prices ?? [])
        .Where(e => Enum.TryParse<DefaultPriceGroup>(e.Group, ignoreCase: true, out _) && DefaultPriceRules.IsValid(e.Min, e.Max))
        .Select(e => new DefaultPriceRange(Enum.Parse<DefaultPriceGroup>(e.Group!, ignoreCase: true), e.Min!.Value, e.Max!.Value,
            string.IsNullOrWhiteSpace(e.Unit) ? "người" : e.Unit.Trim(),
            string.IsNullOrWhiteSpace(e.Source) ? null : e.Source.Trim(),
            Uri.TryCreate(e.SourceUrl, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" ? u.ToString() : null, e.VerifiedAt))
        .GroupBy(r => r.Group).Select(g => g.First())
        .ToList();
}
