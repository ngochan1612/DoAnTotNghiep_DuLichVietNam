using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using TourV.Domain.Common;

namespace TourV.Infrastructure.Osm;

/// <summary>
/// Finds photos of places on Wikimedia Commons (free licences only, as everything on Commons), for places that
/// OpenStreetMap and Wikipedia gave no image. A file counts as a photo of the place when it was taken within 200 m and its
/// title names the place (see <see cref="FileMatches"/>). One geosearch lists the files of an area and resolves every place
/// of that area, like <see cref="WikiEnricher.MatchByLocationAsync"/>. Results, "nothing found" included, are cached in a
/// JSON file so a stopped run continues where it stopped. Only coordinates of public places are sent, nothing about users.
/// </summary>
public sealed partial class CommonsPhotoFinder(HttpClient http, ILogger<CommonsPhotoFinder> logger)
{
    internal const int AreaRadiusMeters = 10_000;
    internal const int AreaLimit = 500;
    /// <summary>Buildings and sights: the photo was taken next to them.</summary>
    internal const double MatchRadiusMeters = 200;
    /// <summary>Lakes, mountains, waterfalls, islands: large, and often photographed from a distance.</summary>
    internal const double WideMatchRadiusMeters = 1_000;
    internal const int MaxPhotosPerPlace = 3;
    private const int MaxFailuresInARow = 3;

    /// <param name="Wide">Large natural place: photos up to 1 km away count.</param>
    public sealed record PlaceQuery(string Key, IReadOnlyList<string> Names, string? ProvinceName, double Lat, double Lng, bool Wide = false)
    {
        public double MatchRadius => Wide ? WideMatchRadiusMeters : MatchRadiusMeters;
    }
    internal sealed record GeoFile(string Title, double Lat, double Lng, double Dist);

    private static readonly JsonSerializerOptions CacheJson = new() { WriteIndented = true };
    private Dictionary<string, string[]> _cache = new(StringComparer.Ordinal);
    private string? _cachePath;
    /// <summary>Commons answers "too many requests" to quick anonymous clients: start at 3 s, slow down on every 429.</summary>
    private TimeSpan _pause = TimeSpan.FromSeconds(3);

    public async Task LoadCacheAsync(string path, CancellationToken ct)
    {
        _cachePath = path;
        if (!File.Exists(path)) return;
        await using var s = File.OpenRead(path);
        _cache = new Dictionary<string, string[]>(
            await JsonSerializer.DeserializeAsync<Dictionary<string, string[]>>(s, cancellationToken: ct) ?? [], StringComparer.Ordinal);
    }

    public async Task SaveCacheAsync(CancellationToken ct)
    {
        if (_cachePath is null) return;
        Directory.CreateDirectory(Path.GetDirectoryName(_cachePath)!);
        var tmp = _cachePath + ".tmp";
        await using (var s = File.Create(tmp))
            await JsonSerializer.SerializeAsync(s, new SortedDictionary<string, string[]>(_cache, StringComparer.Ordinal), CacheJson, ct);
        File.Move(tmp, _cachePath, overwrite: true);
    }

    /// <summary>
    /// Yields each place once it is resolved: its photo files ("File:" prefix removed, nearest first, at most 3) or an
    /// empty list. Places Commons kept refusing are not yielded (they are tried again on the next run).
    /// </summary>
    public async IAsyncEnumerable<(string Key, IReadOnlyList<string> Files)> FindAsync(
        IReadOnlyList<PlaceQuery> places, [EnumeratorCancellation] CancellationToken ct)
    {
        var todo = new List<PlaceQuery>();
        foreach (var p in places.DistinctBy(p => p.Key))
        {
            if (_cache.TryGetValue(p.Key, out var cached)) yield return (p.Key, cached);
            else todo.Add(p);
        }
        if (todo.Count == 0) yield break;
        logger.LogInformation("Looking for Commons photos near {Count} places", todo.Count);

        int requests = 0, failures = 0, found = 0, total = todo.Count;
        while (todo.Count > 0)
        {
            var center = todo[0];
            var files = await GeoSearchAsync(center.Lat, center.Lng, ct);
            requests++;
            if (files is null)
            {
                todo.RemoveAt(0);
                if (++failures >= MaxFailuresInARow)
                {
                    logger.LogWarning("Commons keeps refusing requests: {Count} places are left for the next run", todo.Count);
                    break;
                }
                await Task.Delay(_pause, ct);
                continue;
            }
            failures = 0;

            var resolved = MatchArea(center.Lat, center.Lng, files, todo, center.Key);
            foreach (var (key, photos) in resolved)
            {
                _cache[key] = photos.ToArray();
                if (photos.Count > 0) found++;
                yield return (key, photos);
            }
            var keys = resolved.Select(r => r.Key).ToHashSet(StringComparer.Ordinal);
            todo.RemoveAll(p => keys.Contains(p.Key));
            if (requests % 10 == 0)
            {
                logger.LogInformation("Commons photos: {Done}/{Total} places, {Found} with photos, {Requests} requests",
                    total - todo.Count, total, found, requests);
                await SaveCacheAsync(ct);
            }
            await Task.Delay(_pause, ct);
        }
        await SaveCacheAsync(ct);
        logger.LogInformation("Commons photos done: {Requests} requests, {Found} places with photos", requests, found);
    }

    /// <summary>"Search is too busy" and similar answers: wait and ask again.</summary>
    private static readonly HashSet<string> BusyErrors = ["cirrussearch-too-busy-error", "ratelimited", "maxlag", "internal_api_error_DBQueryTimeoutError"];

    /// <summary>Files within 10 km of a point, nearest first (at most 500). Null when the request fails.</summary>
    private async Task<List<GeoFile>?> GeoSearchAsync(double lat, double lng, CancellationToken ct)
    {
        var url = FormattableString.Invariant(
            $"https://commons.wikimedia.org/w/api.php?action=query&format=json&formatversion=2&list=geosearch&gsnamespace=6&gsradius={AreaRadiusMeters}&gslimit={AreaLimit}&gscoord={lat}%7C{lng}");
        for (var attempt = 1; attempt <= 4; attempt++)
        {
            var body = await GetWithRetryAsync(url, ct);
            if (body is null) return null;
            try
            {
                using var doc = JsonDocument.Parse(body);
                if (doc.RootElement.TryGetProperty("error", out var error))
                {
                    var code = error.TryGetProperty("code", out var c) ? c.GetString() : null;
                    if (code is null || !BusyErrors.Contains(code))
                    {
                        logger.LogWarning("Commons geosearch error: {Error}", error.ToString());
                        return null;
                    }
                    var wait = TimeSpan.FromSeconds(10 * attempt);
                    if (_pause < TimeSpan.FromSeconds(10)) _pause += TimeSpan.FromSeconds(1);
                    logger.LogInformation("Commons search is busy ({Code}), retrying in {Seconds:0}s", code, wait.TotalSeconds);
                    await Task.Delay(wait, ct);
                    continue;
                }
                return doc.RootElement.GetProperty("query").GetProperty("geosearch").EnumerateArray()
                    .Select(i => new GeoFile(i.GetProperty("title").GetString() ?? "", i.GetProperty("lat").GetDouble(),
                        i.GetProperty("lon").GetDouble(), i.GetProperty("dist").GetDouble()))
                    .Where(f => f.Title.Length > 0)
                    .OrderBy(f => f.Dist)
                    .ToList();
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
            {
                logger.LogWarning("Commons geosearch response could not be read: {Message}", ex.Message);
                return null;
            }
        }
        return null;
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
                    logger.LogWarning("Commons API returned {Status}", status);
                    return null;
                }
                var wait = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(5 * attempt * attempt);
                if (status == 429 && _pause < TimeSpan.FromSeconds(10)) _pause += TimeSpan.FromSeconds(1);
                logger.LogInformation("Commons API returned {Status}, retrying in {Seconds:0}s", status, wait.TotalSeconds);
                await Task.Delay(wait, ct);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                logger.LogWarning("Commons API request failed: {Message}", ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(2 * attempt), ct);
            }
        }
        return null;
    }

    /// <summary>
    /// Resolves the places whose whole neighbourhood (200 m, or 1 km for large natural places) lies inside the searched
    /// area: everything within 10 km when fewer than 500 files came back, otherwise up to the farthest file returned.
    /// The centre place is always resolved. Each gets its matching photos within its radius, nearest first.
    /// </summary>
    internal static List<(string Key, IReadOnlyList<string> Files)> MatchArea(double centerLat, double centerLng,
        IReadOnlyList<GeoFile> files, IEnumerable<PlaceQuery> places, string centerKey)
    {
        var reach = files.Count < AreaLimit ? AreaRadiusMeters : files[^1].Dist;
        var result = new List<(string, IReadOnlyList<string>)>();
        foreach (var p in places)
        {
            if (p.Key != centerKey && Geo.HaversineMeters(centerLat, centerLng, p.Lat, p.Lng) > reach - p.MatchRadius) continue;
            var photos = files
                .Select(f => (File: StripPrefix(f.Title), Meters: Geo.HaversineMeters(p.Lat, p.Lng, f.Lat, f.Lng)))
                .Where(f => f.Meters <= p.MatchRadius && WikiEnricher.IsPhoto(f.File) && FileMatches(f.File, p.Names, p.ProvinceName))
                .OrderBy(f => f.Meters)
                .Select(f => f.File)
                .Distinct(StringComparer.Ordinal)
                .Take(MaxPhotosPerPlace)
                .ToList();
            result.Add((p.Key, photos));
        }
        return result;
    }

    private static string StripPrefix(string title) => title.StartsWith("File:", StringComparison.Ordinal) ? title[5..] : title;

    /// <summary>Words that say what kind of place it is or where it is, not which place (normalised, no diacritics).</summary>
    private static readonly HashSet<string> GenericWords =
    [
        // Vietnamese place types
        "nha", "tho", "chua", "den", "mieu", "dinh", "dien", "lang", "tu", "thap", "cau", "cho", "ho", "nui", "deo", "thac",
        "dao", "hon", "bai", "bien", "vinh", "song", "suoi", "hang", "dong", "rung", "vuon", "quoc", "gia", "khu", "du", "lich",
        "di", "tich", "bao", "tang", "vien", "tuong", "dai", "phu", "thanh", "pho", "co", "cu", "cong", "trinh", "ben", "tau",
        // where
        "quan", "huyen", "phuong", "xa", "tinh", "thi", "tran", "tp", "hcm", "tphcm", "vietnam", "saigon", "hanoi", "vn",
        // English place types
        "church", "cathedral", "temple", "pagoda", "shrine", "museum", "park", "lake", "mountain", "hill", "waterfall", "falls",
        "island", "beach", "bay", "cave", "bridge", "market", "tower", "monument", "memorial", "palace", "statue", "house",
        "the", "of", "and", "in", "at", "st", "saint", "national", "city", "old", "new", "view",
    ];

    /// <summary>
    /// Kinds of place, each with its words in Vietnamese and English. A place whose name says its kind ("Bảo tàng Sapa")
    /// only takes files whose title says it too: "Market in Sa Pa" is not a photo of the museum.
    /// </summary>
    private static readonly string[][] Kinds =
    [
        ["bao tang", "museum"],
        ["nha tho", "church", "cathedral", "chapel", "basilica", "giao xu"],
        ["chua", "pagoda", "temple", "den", "mieu", "tu", "tinh xa", "thien vien", "shrine"],
        ["ho", "lake"],
        ["thac", "waterfall", "falls", "cascade"],
        ["cho", "market"],
        ["cau", "bridge"],
        ["bai bien", "beach", "bai"],
        ["dao", "hon", "cu lao", "island", "islet"],
        ["hang", "dong", "cave", "grotto"],
        ["nui", "mountain", "peak", "mount", "deo", "pass"],
        ["cong vien", "park", "garden", "vuon"],
        ["thap", "tower"],
        ["lang", "mausoleum", "tomb"],
        ["tuong dai", "monument", "memorial", "statue", "tuong"],
    ];

    /// <summary>Kinds of place named in the text (words joined by single spaces, padded with spaces).</summary>
    private static IEnumerable<int> KindsIn(string paddedText) =>
        Enumerable.Range(0, Kinds.Length).Where(k => Kinds[k].Any(w => paddedText.Contains(" " + w + " ", StringComparison.Ordinal)));

    /// <summary>Multi-word place names removed before splitting into words.</summary>
    private static readonly string[] GenericPhrases = ["viet nam", "sai gon", "ho chi minh", "ha noi"];

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonWord();

    /// <summary>Lower-case words without diacritics ("Nhà thờ Đức Bà" → nha, tho, duc, ba).</summary>
    internal static string[] Words(string text) =>
        NonWord().Split(TextNormalizer.ForSearch(text)).Where(w => w.Length > 0).ToArray();

    private static string[] TitleWords(string fileTitle)
    {
        var name = StripPrefix(fileTitle).Replace('_', ' ');
        var dot = name.LastIndexOf('.');
        return Words(dot > 0 && name.Length - dot <= 5 ? name[..dot] : name);
    }

    /// <summary>
    /// The file title names the place. Generic words ("nhà thờ", "museum"...) and the province name are left out of the
    /// place's name; what remains are its distinctive words. The title must have the only one if it has at least 5 letters,
    /// both of two, or three quarters of more; or the whole name word for word when it has a distinctive word ("Cầu Rồng").
    /// Street photos ("Đường Xuân Hương...", "... street") only match places whose name has the same word.
    /// </summary>
    internal static bool FileMatches(string fileTitle, IEnumerable<string> names, string? provinceName)
    {
        var title = TitleWords(fileTitle);
        if (title.Length == 0) return false;
        var titleSet = title.ToHashSet(StringComparer.Ordinal);
        var titleText = " " + string.Join(' ', title) + " ";
        var province = provinceName is null ? "" : string.Join(' ', Words(provinceName.Replace("TP.", "", StringComparison.OrdinalIgnoreCase)));
        foreach (var name in names)
        {
            var words = Words(name);
            if (words.Length == 0) continue;
            var street = title[0] is "duong" or "hem" ? title[0] : titleSet.Contains("street") ? "street" : titleSet.Contains("road") ? "road" : null;
            if (street is not null && !words.Contains(street)) continue;

            var phrase = string.Join(' ', words);
            var cleaned = " " + phrase + " ";
            foreach (var generic in GenericPhrases.Append(province).Where(g => g.Length > 0))
                cleaned = cleaned.Replace(" " + generic + " ", " ", StringComparison.Ordinal);
            var distinctive = cleaned.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(w => w.Length >= 2 && !GenericWords.Contains(w)).Distinct().ToArray();
            if (distinctive.Length == 0) continue; // "Nhà thờ", "Khu du lịch": says nothing about which place

            var kinds = KindsIn(cleaned).ToList();
            if (kinds.Count > 0 && !kinds.Intersect(KindsIn(titleText)).Any()) continue; // the museum, not the market

            if (words.Length >= 2 && titleText.Contains(" " + phrase + " ", StringComparison.Ordinal)) return true;
            var hits = distinctive.Count(titleSet.Contains);
            var ok = distinctive.Length switch
            {
                1 => distinctive[0].Length >= 5 && hits == 1,
                2 => hits == 2,
                _ => hits >= (int)Math.Ceiling(distinctive.Length * 0.75),
            };
            if (ok) return true;
        }
        return false;
    }
}
