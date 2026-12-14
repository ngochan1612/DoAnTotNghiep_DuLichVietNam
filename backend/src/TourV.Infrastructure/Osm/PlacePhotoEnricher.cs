using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TourV.Domain.Places;
using TourV.Infrastructure.Persistence;

namespace TourV.Infrastructure.Osm;

public sealed record PhotoEnrichResult(int Candidates, int Resolved, int PlacesWithPhotos, int ImagesAdded);

/// <summary>
/// Adds Wikimedia Commons photos (<see cref="CommonsPhotoFinder"/>) to approved sightseeing, culture and nature places
/// that have no image yet. Restaurants, cafés and hotels are left out: Commons rarely has them and a wrong photo of a
/// business misleads. Run: <c>dotnet run --project src/TourV.Api -- enrich-photos [--max N] [--dry-run]</c>.
/// Safe to run again: places that got images are skipped, and searches are cached in data/osm/cache/commons-photos.json.
/// </summary>
public sealed class PlacePhotoEnricher(AppDbContext db, CommonsPhotoFinder finder, ILogger<PlacePhotoEnricher> logger)
{
    public static readonly string[] CategoryCodes = ["sightseeing", "culture-history", "nature"];
    private const int SaveEvery = 25;

    public async Task<PhotoEnrichResult> RunAsync(string dataRoot, int? max, bool dryRun, CancellationToken ct)
    {
        var query = db.Places.AsNoTracking()
            .Where(p => p.Status == PlaceStatus.Approved && CategoryCodes.Contains(p.Category.Code) && !p.Images.Any())
            .OrderByDescending(p => p.RatingCount).ThenBy(p => p.Name)
            .Select(p => new
            {
                p.Id, p.OsmId, p.Name, p.SearchAliases, Province = p.Province != null ? p.Province.Name : null, p.Location,
                Wide = p.Category.Code == "nature",
            });
        var rows = max is { } m ? await query.Take(m).ToListAsync(ct) : await query.ToListAsync(ct);
        logger.LogInformation("{Count} places without photos to look up on Wikimedia Commons{DryRun}", rows.Count, dryRun ? " (dry run)" : "");

        var places = rows.Select(r => new CommonsPhotoFinder.PlaceQuery(
            r.OsmId ?? r.Id.ToString(),
            [r.Name, .. (r.SearchAliases ?? "").Split(" | ", StringSplitOptions.RemoveEmptyEntries)],
            r.Province, r.Location.Y, r.Location.X, r.Wide)).ToList(); // NetTopologySuite: Y = latitude, X = longitude
        var idByKey = rows.ToDictionary(r => r.OsmId ?? r.Id.ToString(), r => r.Id, StringComparer.Ordinal);

        await finder.LoadCacheAsync(Path.Combine(dataRoot, "osm", "cache", "commons-photos.json"), ct);
        int resolved = 0, withPhotos = 0, added = 0, pending = 0;
        await foreach (var (key, files) in finder.FindAsync(places, ct))
        {
            resolved++;
            if (files.Count == 0 || !idByKey.TryGetValue(key, out var placeId)) continue;
            withPhotos++;
            if (dryRun)
            {
                logger.LogInformation("{Place}: {Files}", rows.First(r => r.Id == placeId).Name, string.Join(" ; ", files));
                continue;
            }
            for (var i = 0; i < files.Count; i++)
                db.PlaceImages.Add(new PlaceImage
                {
                    PlaceId = placeId, Url = WikiEnricher.CommonsImageUrl(files[i]), SourceUrl = WikiEnricher.CommonsPageUrl(files[i]),
                    Attribution = "Wikimedia Commons", DisplayOrder = i,
                });
            added += files.Count;
            if (++pending >= SaveEvery)
            {
                await db.SaveChangesAsync(ct);
                db.ChangeTracker.Clear();
                pending = 0;
            }
        }
        if (pending > 0) await db.SaveChangesAsync(ct);
        return new PhotoEnrichResult(rows.Count, resolved, withPhotos, added);
    }
}
