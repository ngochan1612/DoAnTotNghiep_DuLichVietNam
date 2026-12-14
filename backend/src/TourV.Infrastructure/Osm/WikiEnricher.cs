using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using TourV.Domain.Common;

namespace TourV.Infrastructure.Osm;

/// <summary>Image (Wikimedia Commons) and short description (Vietnamese Wikipedia) for an OSM object.</summary>
/// <remarks>PageImageChecked: the article's lead image was looked up (older cache entries only used Wikidata P18).</remarks>
public sealed record WikiInfo(string? ImageFile, string? WikipediaTitle, string? Extract, bool? PageImageChecked = null);

/// <summary>
/// Looks up Wikidata (P18 image, viwiki sitelink) and the Vietnamese Wikipedia summary.
/// Results are cached in a JSON file next to the OSM data so re-imports work offline and do not hit the APIs again.
/// Only public encyclopedic data is requested; nothing about users is sent.
/// </summary>
public sealed class WikiEnricher(HttpClient http, ILogger<WikiEnricher> logger)
{
    public const string UserAgent = "TourV/0.1 (university graduation project; OSM place import)";
    private static readonly JsonSerializerOptions CacheJson = new() { WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    private Dictionary<string, WikiInfo> _cache = new(StringComparer.OrdinalIgnoreCase);
    private string? _cachePath;

    public async Task LoadCacheAsync(string path, CancellationToken ct)
    {
        _cachePath = path;
        if (!File.Exists(path)) return;
        await using var s = File.OpenRead(path);
        _cache = await JsonSerializer.DeserializeAsync<Dictionary<string, WikiInfo>>(s, cancellationToken: ct)
                 ?? new Dictionary<string, WikiInfo>(StringComparer.OrdinalIgnoreCase);
        _cache = new Dictionary<string, WikiInfo>(_cache, StringComparer.OrdinalIgnoreCase);
    }

    public async Task SaveCacheAsync(CancellationToken ct)
    {
        if (_cachePath is null) return;
        Directory.CreateDirectory(Path.GetDirectoryName(_cachePath)!);
        await using var s = File.Create(_cachePath);
        await JsonSerializer.SerializeAsync(s, new SortedDictionary<string, WikiInfo>(_cache), CacheJson, ct);
    }

    /// <summary>Key: Wikidata id ("Q123"). wikipediaTag is the OSM "wikipedia" tag ("vi:Chợ Bến Thành") if any.</summary>
    public async Task<IReadOnlyDictionary<string, WikiInfo>> GetAsync(
        IReadOnlyCollection<(string Qid, string? WikipediaTag)> items, CancellationToken ct)
    {
        // Cached without an image but with an article: look again for the article's lead image (once).
        var missing = items.Where(i => !_cache.TryGetValue(i.Qid, out var c) || c is { ImageFile: null, WikipediaTitle: not null, PageImageChecked: not true })
            .DistinctBy(i => i.Qid).ToList();
        // Batches of 20: the TextExtracts API returns at most 20 intro extracts per request.
        foreach (var batch in missing.Chunk(20))
        {
            var entities = await FetchWikidataAsync(batch.Select(b => b.Qid), ct);
            if (entities is null) continue; // request failed: not cached, retried on the next import
            var titles = batch.ToDictionary(b => b.Qid, b =>
                b.WikipediaTag is { } tag && tag.StartsWith("vi:", StringComparison.Ordinal) ? tag[3..]
                : entities.TryGetValue(b.Qid, out var e) ? e.ViTitle : null);
            var pages = await FetchPagesAsync(titles.Values.OfType<string>().Distinct().ToList(), ct);
            if (pages is null) continue;
            foreach (var (qid, _) in batch)
            {
                entities.TryGetValue(qid, out var e);
                var title = titles[qid];
                var page = title is not null ? pages.GetValueOrDefault(title) : default;
                _cache[qid] = new WikiInfo(e.Image ?? page.Image, title, page.Extract, true);
            }
            await SaveCacheAsync(ct);
            await Task.Delay(_pause, ct); // be gentle with the public APIs
        }
        return items.Where(i => _cache.ContainsKey(i.Qid)).DistinctBy(i => i.Qid).ToDictionary(i => i.Qid, i => _cache[i.Qid]);
    }

    private async Task<Dictionary<string, (string? Image, string? ViTitle)>?> FetchWikidataAsync(IEnumerable<string> qids, CancellationToken ct)
    {
        var result = new Dictionary<string, (string?, string?)>(StringComparer.OrdinalIgnoreCase);
        var url = "https://www.wikidata.org/w/api.php?action=wbgetentities&format=json&props=claims%7Csitelinks&sitefilter=viwiki&ids="
                  + Uri.EscapeDataString(string.Join('|', qids));
        try
        {
            var body = await GetWithRetryAsync(url, ct);
            if (body is null) return null;
            using var doc = JsonDocument.Parse(body);
            if (!doc.RootElement.TryGetProperty("entities", out var entities)) return result;
            foreach (var entity in entities.EnumerateObject())
            {
                string? image = null, title = null;
                if (entity.Value.TryGetProperty("claims", out var claims) && claims.TryGetProperty("P18", out var p18)
                    && p18.GetArrayLength() > 0
                    && p18[0].GetProperty("mainsnak").TryGetProperty("datavalue", out var dv))
                    image = dv.GetProperty("value").GetString();
                if (entity.Value.TryGetProperty("sitelinks", out var links) && links.TryGetProperty("viwiki", out var vi))
                    title = vi.GetProperty("title").GetString();
                result[entity.Name] = (image, title);
            }
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            logger.LogWarning("Wikidata response could not be read: {Message}", ex.Message);
            return null;
        }
        return result;
    }

    /// <summary>
    /// Plain-text intro and lead image of up to 20 Vietnamese Wikipedia articles in one request. Key: requested title.
    /// Only free images stored on Wikimedia Commons are kept (pilicense=free; files local to vi.wikipedia are skipped).
    /// </summary>
    private async Task<Dictionary<string, (string? Extract, string? Image)>?> FetchPagesAsync(IReadOnlyList<string> titles, CancellationToken ct)
    {
        var result = new Dictionary<string, (string? Extract, string? Image)>(StringComparer.Ordinal);
        if (titles.Count == 0) return result;
        var url = "https://vi.wikipedia.org/w/api.php?action=query&format=json&formatversion=2&prop=extracts%7Cpageimages&exintro=1&explaintext=1"
                  + "&exlimit=20&piprop=name%7Coriginal&pilicense=free&pilimit=20&redirects=1&titles=" + Uri.EscapeDataString(string.Join('|', titles));
        var body = await GetWithRetryAsync(url, ct);
        if (body is null) return null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            var query = doc.RootElement.GetProperty("query");
            // Requested title -> final title (normalisation such as "_" -> " ", then redirects).
            var map = titles.ToDictionary(t => t, t => t, StringComparer.Ordinal);
            foreach (var step in new[] { "normalized", "redirects" })
            {
                if (!query.TryGetProperty(step, out var arr)) continue;
                foreach (var item in arr.EnumerateArray())
                {
                    var from = item.GetProperty("from").GetString()!;
                    var to = item.GetProperty("to").GetString()!;
                    foreach (var key in map.Where(kv => kv.Value == from).Select(kv => kv.Key).ToList()) map[key] = to;
                }
            }
            var byTitle = new Dictionary<string, (string? Extract, string? Image)>(StringComparer.Ordinal);
            foreach (var page in query.GetProperty("pages").EnumerateArray())
            {
                var text = page.TryGetProperty("extract", out var ex) && ex.GetString() is { Length: > 0 } t ? t : null;
                string? image = null;
                if (page.TryGetProperty("pageimage", out var pi) && page.TryGetProperty("original", out var original)
                    && original.TryGetProperty("source", out var src) && src.GetString()?.Contains("/wikipedia/commons/", StringComparison.Ordinal) == true
                    && pi.GetString() is { } file && IsPhoto(file))
                    image = file;
                if (text is not null || image is not null) byTitle[page.GetProperty("title").GetString()!] = (text, image);
            }
            foreach (var (requested, final) in map)
                if (byTitle.TryGetValue(final, out var page)) result[requested] = page;
            return result;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            logger.LogWarning("Wikipedia response could not be read: {Message}", ex.Message);
            return null;
        }
    }

    /// <summary>GET with up to 3 retries on 429/5xx (honours Retry-After). Null when it keeps failing.</summary>
    private async Task<string?> GetWithRetryAsync(string url, CancellationToken ct)
    {
        for (var attempt = 1; attempt <= 4; attempt++)
        {
            try
            {
                using var response = await http.GetAsync(url, ct);
                if (response.IsSuccessStatusCode) return await response.Content.ReadAsStringAsync(ct);
                var status = (int)response.StatusCode;
                if (status != 429 && status < 500)
                {
                    logger.LogWarning("Wiki API returned {Status}", status);
                    return null;
                }
                var wait = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(2 * attempt * attempt);
                if (status == 429 && _pause < TimeSpan.FromSeconds(10)) _pause += TimeSpan.FromSeconds(1); // slow down for good
                logger.LogInformation("Wiki API returned {Status}, retrying in {Seconds:0}s", status, wait.TotalSeconds);
                await Task.Delay(wait, ct);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                logger.LogWarning("Wiki API request failed: {Message}", ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(2 * attempt), ct);
            }
        }
        return null;
    }

    /// <summary>geosearch maximums for normal clients: 10 km radius, 500 articles.</summary>
    internal const int AreaRadiusMeters = 10_000;
    internal const int AreaLimit = 500;
    /// <summary>An article this close to a place, with the same name, is that place.</summary>
    internal const double MatchRadiusMeters = 1_000;
    /// <summary>Stop after this many failed requests in a row (Wikipedia keeps refusing); the rest waits for the next import.</summary>
    private const int MaxFailuresInARow = 3;

    /// <summary>
    /// Pause between requests to vi.wikipedia.org. Anonymous clients get HTTP 429 after about 20 requests a minute,
    /// so start at 3 s and slow down further on every 429.
    /// </summary>
    private TimeSpan _pause = TimeSpan.FromSeconds(3);

    internal sealed record GeoArticle(string Title, double Lat, double Lng, double Dist);

    /// <summary>
    /// Places without a Wikidata tag: a Vietnamese Wikipedia article within 1 km whose title (without "(…)") is the place's
    /// name or one of its other names. Exact match only, so "Chợ vải Hội An" never gets the "Hội An" article.
    /// One request lists the articles of a 10 km area and resolves every place of that area (see <see cref="MatchArea"/>),
    /// which keeps the number of requests low. Key: the caller's key (OSM id). Results, "no match" included, are cached as
    /// "geo:&lt;key&gt;".
    /// </summary>
    public async Task<IReadOnlyDictionary<string, WikiInfo>> MatchByLocationAsync(
        IReadOnlyCollection<(string Key, IReadOnlyList<string> Names, double Lat, double Lng)> places, CancellationToken ct)
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        var todo = places.Where(p => !_cache.ContainsKey("geo:" + p.Key)).DistinctBy(p => p.Key).ToList();
        if (todo.Count > 0) logger.LogInformation("Looking for Wikipedia articles near {Count} places", todo.Count);
        int requests = 0, failures = 0, total = todo.Count;
        while (todo.Count > 0)
        {
            var center = todo[0];
            var articles = await GeoSearchAsync(center.Lat, center.Lng, ct);
            requests++;
            if (articles is null)
            {
                todo.RemoveAt(0); // not cached: tried again on the next import
                if (++failures >= MaxFailuresInARow)
                {
                    logger.LogWarning("Wikipedia keeps refusing requests: {Count} places are left for the next import", todo.Count);
                    break;
                }
                await Task.Delay(_pause, ct);
                continue;
            }
            failures = 0;

            var resolved = MatchArea(center.Lat, center.Lng, articles, todo, center.Key);
            foreach (var (key, title) in resolved)
            {
                if (title is null) _cache["geo:" + key] = new WikiInfo(null, null, null, true);
                else found[key] = title;
            }
            var keys = resolved.Select(r => r.Key).ToHashSet(StringComparer.Ordinal);
            todo.RemoveAll(p => keys.Contains(p.Key));
            if (requests % 10 == 0)
            {
                logger.LogInformation("Wikipedia geosearch: {Done}/{Count} places, {Requests} requests", total - todo.Count, total, requests);
                await SaveCacheAsync(ct);
            }
            await Task.Delay(_pause, ct);
        }

        foreach (var batch in found.Chunk(20))
        {
            var pages = await FetchPagesAsync(batch.Select(b => b.Value).Distinct().ToList(), ct);
            if (pages is null) continue;
            foreach (var (key, title) in batch)
            {
                var page = pages.GetValueOrDefault(title);
                _cache["geo:" + key] = new WikiInfo(page.Image, title, page.Extract, true);
            }
            await Task.Delay(_pause, ct);
        }
        await SaveCacheAsync(ct);
        logger.LogInformation("Wikipedia geosearch done: {Requests} requests, {Found} places matched", requests, found.Count);
        return places.DistinctBy(p => p.Key)
            .Where(p => _cache.TryGetValue("geo:" + p.Key, out var info) && info.WikipediaTitle is not null)
            .ToDictionary(p => p.Key, p => _cache["geo:" + p.Key], StringComparer.Ordinal);
    }

    /// <summary>Articles within 10 km of a point, nearest first (at most 500). Null when the request fails.</summary>
    private async Task<List<GeoArticle>?> GeoSearchAsync(double lat, double lng, CancellationToken ct)
    {
        var url = FormattableString.Invariant(
            $"https://vi.wikipedia.org/w/api.php?action=query&format=json&formatversion=2&list=geosearch&gsradius={AreaRadiusMeters}&gslimit={AreaLimit}&gscoord={lat}%7C{lng}");
        var body = await GetWithRetryAsync(url, ct);
        if (body is null) return null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.GetProperty("query").GetProperty("geosearch").EnumerateArray()
                .Select(i => new GeoArticle(i.GetProperty("title").GetString() ?? "", i.GetProperty("lat").GetDouble(),
                    i.GetProperty("lon").GetDouble(), i.GetProperty("dist").GetDouble()))
                .Where(a => a.Title.Length > 0)
                .OrderBy(a => a.Dist)
                .ToList();
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            logger.LogWarning("Wikipedia geosearch response could not be read: {Message}", ex.Message);
            return null;
        }
    }

    /// <summary>
    /// Resolves the places whose whole 1 km neighbourhood lies inside the searched area: everything within 10 km when
    /// fewer than 500 articles came back, otherwise only up to the farthest article returned. Each resolved place gets
    /// the nearest article within 1 km with the same name, or null. The place the search was centred on is always resolved.
    /// </summary>
    internal static List<(string Key, string? Title)> MatchArea(double centerLat, double centerLng, IReadOnlyList<GeoArticle> articles,
        IEnumerable<(string Key, IReadOnlyList<string> Names, double Lat, double Lng)> places, string centerKey)
    {
        var covered = (articles.Count < AreaLimit ? AreaRadiusMeters : articles[^1].Dist) - MatchRadiusMeters;
        var result = new List<(string, string?)>();
        foreach (var p in places)
        {
            if (p.Key != centerKey && Geo.HaversineMeters(centerLat, centerLng, p.Lat, p.Lng) > covered) continue;
            var title = articles
                .Select(a => (a.Title, Meters: Geo.HaversineMeters(p.Lat, p.Lng, a.Lat, a.Lng)))
                .Where(a => a.Meters <= MatchRadiusMeters && TitleMatches(a.Title, p.Names))
                .OrderBy(a => a.Meters)
                .Select(a => a.Title)
                .FirstOrDefault();
            result.Add((p.Key, title));
        }
        return result;
    }

    private static readonly HashSet<string> PhotoExtensions = [".jpg", ".jpeg", ".png", ".webp", ".tif", ".tiff"];
    private static readonly Regex NotPhoto = new(
        @"(?<![a-z])(map|maps|locator|logo|flag|coat_of_arms|emblem|seal_of|icon)(?![a-z])|bản_đồ|huy_hiệu|quốc_kỳ",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// A photo, not a location map, flag or logo: articles without a photo often have "Vietnam_location_map.svg" as their
    /// lead image, which must not be shown as the picture of a place.
    /// </summary>
    public static bool IsPhoto(string file)
    {
        var name = file.Trim().Replace(' ', '_');
        return PhotoExtensions.Contains(Path.GetExtension(name).ToLowerInvariant()) && !NotPhoto.IsMatch(name);
    }

    /// <summary>The article title without its "(…)" qualifier is one of the names (ignoring case and diacritics).</summary>
    internal static bool TitleMatches(string title, IEnumerable<string> names)
    {
        var paren = title.IndexOf(" (", StringComparison.Ordinal);
        var key = TextNormalizer.ForSearch(paren > 0 ? title[..paren] : title);
        return key.Length >= 4 && names.Any(n => TextNormalizer.ForSearch(n) == key);
    }

    public static string CommonsImageUrl(string file) =>
        "https://commons.wikimedia.org/wiki/Special:FilePath/" + Uri.EscapeDataString(file.Replace(' ', '_')) + "?width=1024";

    public static string CommonsPageUrl(string file) =>
        "https://commons.wikimedia.org/wiki/File:" + Uri.EscapeDataString(file.Replace(' ', '_'));

    /// <summary>Keeps the first sentences up to about maxLength characters.</summary>
    public static string ShortenExtract(string extract, int maxLength = 900)
    {
        var text = extract.Trim();
        if (text.Length <= maxLength) return text;
        var cut = text.LastIndexOf(". ", maxLength, StringComparison.Ordinal);
        return cut > maxLength / 2 ? text[..(cut + 1)] : text[..maxLength].TrimEnd() + "…";
    }
}
