using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NetTopologySuite.Geometries;
using NetTopologySuite.Geometries.Prepared;
using TourV.Application.Places;
using TourV.Domain.Common;
using TourV.Domain.Places;
using TourV.Infrastructure.Persistence;

namespace TourV.Infrastructure.Osm;

public sealed record OsmImportOptions(string FilePath, int? MaxPerProvince = null, bool Enrich = true, bool DryRun = false);

public sealed record OsmImportResult(
    int Read, int Mapped, int Selected, int Created, int Updated, int SkippedEdited, int WithoutProvince, int ImagesAdded, int DescriptionsAdded);

/// <summary>
/// Imports places from an Overpass JSON file ("out center tags"). Idempotent: the OsmId ("node/123") identifies a
/// place, so running the import again updates instead of duplicating. Places edited by an admin are left alone.
/// </summary>
public sealed class OsmImporter(AppDbContext db, WikiEnricher wiki, ILogger<OsmImporter> logger)
{
    private const string WikipediaCredit = "\n\nNguồn: Wikipedia tiếng Việt (CC BY-SA 4.0).";
    /// <summary>Categories looked up on Wikipedia by name and location (not cafés, restaurants, hotels or emergency facilities).</summary>
    private static readonly HashSet<string> LooksUpByLocation =
        [OsmPlaceMapper.Categories.Sightseeing, OsmPlaceMapper.Categories.Nature, OsmPlaceMapper.Categories.CultureHistory];

    /// <summary>About 5 km at Vietnam's latitudes (planar distance in degrees).</summary>
    private const double NearestProvinceMaxDegrees = 0.05;

    private sealed record Candidate(string OsmId, string Name, double Lat, double Lng, IReadOnlyDictionary<string, string> Tags,
        OsmMapping Mapping, double Score)
    {
        public int? ProvinceId { get; set; }
    }

    public async Task<OsmImportResult> ImportAsync(OsmImportOptions options, CancellationToken ct)
    {
        var (read, candidates) = await ReadAsync(options.FilePath, ct);
        logger.LogInformation("{File}: {Read} elements, {Mapped} mapped to a category", Path.GetFileName(options.FilePath), read, candidates.Count);

        await AssignProvincesAsync(candidates, ct);

        // One place mapped several times in OSM (a market as a node, a building and an area): keep the best of each.
        var keep = OsmPlaceMapper.KeepDistinct(candidates
            .Select(c => (TextNormalizer.ForSearch(c.Name), c.Lat, c.Lng, c.Score, c.OsmId)).ToList());
        if (keep.Count < candidates.Count)
            logger.LogInformation("{Count} elements dropped: same name within {Meters} m of another", candidates.Count - keep.Count, OsmPlaceMapper.DuplicateMeters);
        var selected = keep.Select(i => candidates[i]).ToList();
        if (options.MaxPerProvince is { } max)
            selected = selected.Where(c => c.ProvinceId is not null)
                .GroupBy(c => c.ProvinceId)
                .SelectMany(g => g.OrderByDescending(c => c.Score).ThenBy(c => c.OsmId).Take(max))
                .ToList();

        var categories = await db.Categories.ToDictionaryAsync(c => c.Code, c => c.Id, ct);
        var tags = await db.Tags.ToDictionaryAsync(t => t.Code, t => t.Id, ct);
        var osmIds = selected.Select(c => c.OsmId).ToList();
        var existing = await db.Places.IgnoreQueryFilters().Include(p => p.Tags).Include(p => p.Images).AsSplitQuery()
            .Where(p => p.OsmId != null && osmIds.Contains(p.OsmId))
            .ToDictionaryAsync(p => p.OsmId!, ct);

        Dictionary<string, WikiInfo> wikiInfo = [];
        Dictionary<string, WikiInfo> byLocation = new(StringComparer.Ordinal);
        if (options.Enrich)
        {
            await wiki.LoadCacheAsync(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(options.FilePath))!, "..", "cache", "wiki-cache.json"), ct);
            var lookups = selected
                .Where(c => c.Tags.ContainsKey("wikidata")) // cached items are not requested again
                .Select(c => (c.Tags["wikidata"], c.Tags.GetValueOrDefault("wikipedia")))
                .ToList();
            if (lookups.Count > 0)
            {
                logger.LogInformation("Looking up {Count} Wikidata items (cached results are reused)", lookups.Count);
                wikiInfo = (await wiki.GetAsync(lookups, ct)).ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);
            }

            // Sights without a Wikidata tag that still lack a photo or description: Wikipedia article nearby with the same name.
            var nearby = selected
                .Where(c => !c.Tags.ContainsKey("wikidata") && LooksUpByLocation.Contains(c.Mapping.CategoryCode)
                            && !(existing.TryGetValue(c.OsmId, out var p) && p.Images.Count > 0 && !string.IsNullOrWhiteSpace(p.Description)))
                .Select(c => (c.OsmId, (IReadOnlyList<string>)OsmPlaceMapper.AlternativeNames(c.Tags).Prepend(c.Name).ToList(), c.Lat, c.Lng))
                .ToList();
            if (nearby.Count > 0)
                foreach (var (key, info) in await wiki.MatchByLocationAsync(nearby, ct))
                    byLocation[key] = info;
        }

        int created = 0, updated = 0, skipped = 0, images = 0, descriptions = 0;
        foreach (var c in selected)
        {
            if (!categories.TryGetValue(c.Mapping.CategoryCode, out var categoryId))
            {
                logger.LogWarning("Category {Code} missing in database, {OsmId} skipped", c.Mapping.CategoryCode, c.OsmId);
                continue;
            }

            if (existing.TryGetValue(c.OsmId, out var place))
            {
                if (place.IsManuallyEdited) { skipped++; continue; }
                updated++;
            }
            else
            {
                place = new Place { OsmId = c.OsmId, Source = PlaceSource.Osm, Status = PlaceStatus.Approved };
                db.Places.Add(place);
                existing[c.OsmId] = place;
                created++;
            }

            // Images and description: OSM tags first, then Wikidata/Wikipedia.
            WikiInfo? info = c.Tags.TryGetValue("wikidata", out var qid) && wikiInfo.TryGetValue(qid, out var wi) ? wi
                : byLocation.GetValueOrDefault(c.OsmId);

            place.SetName(VietnameseName(c, info));
            // The OSM name stays searchable when the Wikipedia title replaced it ("Lung Khuy Cave").
            place.SetAliases(OsmPlaceMapper.AlternativeNames(c.Tags).Prepend(c.Name));
            place.Location = Geo.Point(c.Lat, c.Lng);
            place.CategoryId = categoryId;
            place.ProvinceId = c.ProvinceId ?? place.ProvinceId;
            place.Address = PlaceMapping.Clip(OsmPlaceMapper.Address(c.Tags), Place.AddressMaxLength) ?? place.Address;
            place.IsOutdoor = c.Mapping.IsOutdoor;
            place.Phone = PlaceMapping.Clip(PlaceMapping.Trimmed(c.Tags.GetValueOrDefault("phone") ?? c.Tags.GetValueOrDefault("contact:phone"))?.Split(';')[0], 50) ?? place.Phone;
            if (c.Tags.TryGetValue("opening_hours", out var oh))
            {
                place.OpeningHoursText = PlaceMapping.Clip(PlaceMapping.NormalizeOpeningHours(oh, out var json), 500);
                place.OpeningHours = json is { Length: <= 2000 } ? json : null;
            }

            var tagIds = c.Mapping.TagCodes.Where(tags.ContainsKey).Select(code => tags[code]).ToHashSet();
            place.Tags.RemoveAll(t => !tagIds.Contains(t.TagId));
            foreach (var id in tagIds.Where(id => place.Tags.All(t => t.TagId != id)))
                place.Tags.Add(new PlaceTag { PlaceId = place.Id, TagId = id });

            if (place.Images.Count == 0)
            {
                var file = new[] { CommonsFileFromTag(c.Tags.GetValueOrDefault("wikimedia_commons")), info?.ImageFile }
                    .FirstOrDefault(f => f is not null && WikiEnricher.IsPhoto(f));
                if (file is not null)
                {
                    place.Images.Add(new PlaceImage
                    {
                        PlaceId = place.Id, Url = WikiEnricher.CommonsImageUrl(file), SourceUrl = WikiEnricher.CommonsPageUrl(file),
                        Attribution = "Wikimedia Commons", DisplayOrder = 0,
                    });
                    images++;
                }
            }
            if (string.IsNullOrWhiteSpace(place.Description) && !string.IsNullOrWhiteSpace(info?.Extract))
            {
                place.Description = WikiEnricher.ShortenExtract(info.Extract, Place.DescriptionMaxLength - WikipediaCredit.Length - 10) + WikipediaCredit;
                descriptions++;
            }
        }

        var withoutProvince = selected.Count(c => c.ProvinceId is null);
        if (!options.DryRun) await db.SaveChangesAsync(ct);
        return new OsmImportResult(read, candidates.Count, selected.Count, created, updated, skipped, withoutProvince, images, descriptions);
    }

    /// <summary>
    /// The app is in Vietnamese: when OSM has no name:vi and the name has no Vietnamese diacritics
    /// ("Lung Khuy Cave"), use the Vietnamese Wikipedia title ("Hang Lùng Khúy") without its "(…)" qualifier.
    /// </summary>
    internal static string VietnameseName(string osmName, bool hasNameVi, string? wikipediaTitle)
    {
        if (hasNameVi || string.IsNullOrWhiteSpace(wikipediaTitle)) return osmName;
        var looksVietnamese = !string.Equals(TextNormalizer.ForSearch(osmName), osmName.Trim().ToLowerInvariant(), StringComparison.Ordinal);
        if (looksVietnamese) return osmName;
        var paren = wikipediaTitle.IndexOf(" (", StringComparison.Ordinal);
        var title = (paren > 0 ? wikipediaTitle[..paren] : wikipediaTitle).Trim();
        return title.Length is > 0 and <= Place.NameMaxLength ? title : osmName;
    }

    private static string VietnameseName(Candidate c, WikiInfo? info) =>
        VietnameseName(c.Name, c.Tags.ContainsKey("name:vi"), info?.WikipediaTitle);

    private static string? CommonsFileFromTag(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var v = value.Trim();
        return v.StartsWith("File:", StringComparison.OrdinalIgnoreCase) ? v[5..] : null; // "Category:..." is not a single image
    }

    private static async Task<(int Read, List<Candidate> Candidates)> ReadAsync(string path, CancellationToken ct)
    {
        await using var stream = File.OpenRead(path);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        var result = new List<Candidate>();
        var read = 0;
        foreach (var e in doc.RootElement.GetProperty("elements").EnumerateArray())
        {
            read++;
            if (!e.TryGetProperty("tags", out var tagsEl)) continue;
            var tags = tagsEl.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString() ?? string.Empty);
            var name = OsmPlaceMapper.Name(tags);
            var mapping = OsmPlaceMapper.Map(tags);
            if (string.IsNullOrWhiteSpace(name) || mapping is null) continue;

            double lat, lng;
            if (e.TryGetProperty("lat", out var latEl)) { lat = latEl.GetDouble(); lng = e.GetProperty("lon").GetDouble(); }
            else if (e.TryGetProperty("center", out var center)) { lat = center.GetProperty("lat").GetDouble(); lng = center.GetProperty("lon").GetDouble(); }
            else continue;

            var osmId = $"{e.GetProperty("type").GetString()}/{e.GetProperty("id").GetInt64()}";
            result.Add(new Candidate(osmId, name.Length > Place.NameMaxLength ? name[..Place.NameMaxLength] : name,
                lat, lng, tags, mapping, OsmPlaceMapper.NotabilityScore(tags)));
        }
        // The same object can appear twice when several query parts match it.
        return (read, result.DistinctBy(c => c.OsmId).ToList());
    }

    /// <summary>Point-in-polygon in memory with prepared geometries: much faster than one SQL query per place.</summary>
    private async Task AssignProvincesAsync(List<Candidate> candidates, CancellationToken ct)
    {
        var provinces = await db.Provinces.AsNoTracking().Where(p => p.Boundary != null)
            .Select(p => new { p.Id, p.Boundary }).ToListAsync(ct);
        if (provinces.Count == 0)
        {
            logger.LogWarning("No province boundaries in the database: places are imported without a province");
            return;
        }
        var prepared = provinces.Select(p => (p.Id, p.Boundary, Prepared: PreparedGeometryFactory.Prepare(p.Boundary!))).ToList();
        foreach (var c in candidates)
        {
            var point = new Point(c.Lng, c.Lat);
            var match = prepared.FirstOrDefault(p => p.Prepared.Covers(point));
            if (match.Id > 0) { c.ProvinceId = match.Id; continue; }

            // Coast and islands: the simplified boundary can miss a point by a few hundred metres.
            var nearest = prepared.Select(p => (p.Id, Distance: p.Boundary!.Distance(point))).MinBy(p => p.Distance);
            c.ProvinceId = nearest.Distance <= NearestProvinceMaxDegrees ? nearest.Id : null;
        }
    }
}
