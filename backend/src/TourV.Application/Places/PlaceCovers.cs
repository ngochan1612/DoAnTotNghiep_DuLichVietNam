using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using TourV.Application.Abstractions;
using TourV.Domain.Common;
using TourV.Domain.Places;

namespace TourV.Application.Places;

/// <summary>
/// A free-licence photo (Wikimedia Commons) from data/seed/place-illustrations.json, used as the cover of a place
/// that has no photo yet. The app always labels it "Ảnh minh họa" with the author and licence.
/// </summary>
public sealed record PlaceIllustration(
    string Key,
    IReadOnlyList<string> CategoryCodes,
    /// <summary>Whole words or phrases matched on the lower-case name WITH diacritics ("phở" never matches "phố").</summary>
    IReadOnlyList<string> Keywords,
    /// <summary>Vietnamese words written without diacritics ("pho"), used only when the name has no diacritics at all.</summary>
    IReadOnlyList<string> UnaccentedKeywords,
    /// <summary>Used for a place of these categories when no keyword matches (one of them, by place, when there are several).</summary>
    bool IsDefault,
    string ImageUrl,
    string Attribution,
    string SourceUrl);

public interface IPlaceIllustrationCatalog
{
    /// <summary>In file order: the first matching item wins.</summary>
    IReadOnlyList<PlaceIllustration> Items { get; }
}

/// <summary>
/// Picks the illustration of a place from its category and the dish or kind of place in its name
/// ("Phở Thìn" → phở, "Bánh mì Huỳnh Hoa" → bánh mì, "Mây Homestay" → homestay). Pure, unit tested.
/// </summary>
public sealed class IllustrationMatcher
{
    private readonly List<(PlaceIllustration Item, string[][] Keywords, string[][] Unaccented)> rules;

    public IllustrationMatcher(IEnumerable<PlaceIllustration> items) =>
        rules = items.Select(i => (i, i.Keywords.Select(Words).ToArray(), i.UnaccentedKeywords.Select(Words).ToArray())).ToList();

    /// <summary>
    /// Null when the category has no illustration (sightseeing, nature, emergency facilities...). Without a matching keyword
    /// the category default is used; when the category has several (food: different dishes), <paramref name="placeId"/>
    /// picks one by a stable hash, so neighbouring restaurants do not all show the same photo (the first without an id).
    /// </summary>
    public PlaceIllustration? Match(string? categoryCode, string? name, Guid? placeId = null)
    {
        if (string.IsNullOrEmpty(categoryCode)) return null;
        var words = Words(name ?? string.Empty);
        var plain = !HasMarks(name ?? string.Empty);
        var defaults = new List<PlaceIllustration>();
        foreach (var (item, keywords, unaccented) in rules)
        {
            if (!item.CategoryCodes.Contains(categoryCode)) continue;
            if (keywords.Any(k => ContainsPhrase(words, k)) || (plain && unaccented.Any(k => ContainsPhrase(words, k)))) return item;
            if (item.IsDefault) defaults.Add(item);
        }
        return defaults.Count == 0 ? null : defaults[placeId is { } id ? StableIndex(id, defaults.Count) : 0];
    }

    /// <summary>
    /// FNV-1a over the bytes of the id, then a final mix (MurmurHash3 fmix32) so every bit counts even for a small count:
    /// the same place always gets the same index, on every run and machine.
    /// </summary>
    public static int StableIndex(Guid id, int count)
    {
        var hash = 2166136261u;
        foreach (var b in id.ToByteArray()) hash = (hash ^ b) * 16777619u;
        hash ^= hash >> 16;
        hash *= 0x85ebca6bu;
        hash ^= hash >> 13;
        hash *= 0xc2b2ae35u;
        hash ^= hash >> 16;
        return (int)(hash % (uint)count);
    }

    /// <summary>Lower-case words of a text in composed form (NFC), split on anything that is not a letter or digit.</summary>
    public static string[] Words(string text)
    {
        var words = new List<string>();
        var current = new StringBuilder();
        foreach (var c in text.Normalize(NormalizationForm.FormC).ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c) || CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                current.Append(c);
            }
            else if (current.Length > 0)
            {
                words.Add(current.ToString());
                current.Clear();
            }
        }
        if (current.Length > 0) words.Add(current.ToString());
        return [.. words];
    }

    /// <summary>The name has a Vietnamese (or other non-ASCII) letter, so it was written with diacritics.</summary>
    public static bool HasMarks(string text) => text.Any(c => c > 127 && char.IsLetter(c));

    private static bool ContainsPhrase(string[] words, string[] phrase)
    {
        if (phrase.Length == 0) return false;
        for (var i = 0; i + phrase.Length <= words.Length; i++)
        {
            var j = 0;
            while (j < phrase.Length && words[i + j] == phrase[j]) j++;
            if (j == phrase.Length) return true;
        }
        return false;
    }
}

/// <summary>The cover shown for a place in lists and on its page.</summary>
public sealed record PlaceCover(string? Url, PlaceCoverKind Kind, string? Attribution, string? SourceUrl)
{
    public static readonly PlaceCover None = new(null, PlaceCoverKind.None, null, null);

    /// <summary>
    /// Priority (chốt 04/12/2026): the first official photo, else the newest photo of a public post about the place,
    /// else the illustration of its kind, else nothing (the app shows the category icon).
    /// </summary>
    public static PlaceCover Choose(PlaceImage? official, string? postPhotoUrl, PlaceIllustration? illustration) =>
        official is not null ? new(official.Url, PlaceCoverKind.Official, official.Attribution, official.SourceUrl)
        : postPhotoUrl is not null ? new(postPhotoUrl, PlaceCoverKind.Post, null, null)
        : illustration is not null ? new(illustration.ImageUrl, PlaceCoverKind.Illustration, illustration.Attribution, illustration.SourceUrl)
        : None;
}

/// <summary>Keeps Place.CoverImageUrl / CoverKind in step with official photos, public post photos and illustrations.</summary>
public interface IPlaceCoverService
{
    /// <summary>After the photos, name or category of these places changed, or a post about them was added.</summary>
    Task RefreshAsync(IEnumerable<Guid> placeIds, CancellationToken ct);

    /// <summary>The places tagged in a post, after the post was deleted, hidden, shown again or its visibility changed.</summary>
    Task RefreshForPostAsync(Guid postId, CancellationToken ct);

    /// <summary>Every place (on start, nightly, after an OSM import). Returns how many covers changed.</summary>
    Task<int> RefreshAllAsync(CancellationToken ct);
}

public sealed class PlaceCoverService(IAppDbContext db, IPlaceIllustrationCatalog catalog) : IPlaceCoverService
{
    private const int ChunkSize = 1000;
    private IllustrationMatcher? matcher;
    private IllustrationMatcher Matcher => matcher ??= new IllustrationMatcher(catalog.Items);

    public async Task RefreshAsync(IEnumerable<Guid> placeIds, CancellationToken ct)
    {
        foreach (var chunk in placeIds.Distinct().Chunk(ChunkSize))
            await RefreshCoreAsync(chunk, ct);
    }

    public async Task RefreshForPostAsync(Guid postId, CancellationToken ct) =>
        await RefreshAsync(await db.PostPlaces.Where(pp => pp.PostId == postId).Select(pp => pp.PlaceId).ToListAsync(ct), ct);

    public Task<int> RefreshAllAsync(CancellationToken ct) => RefreshCoreAsync(null, ct);

    private async Task<int> RefreshCoreAsync(Guid[]? ids, CancellationToken ct)
    {
        IQueryable<Place> places = db.Places.AsNoTracking();
        IQueryable<PlaceImage> images = db.PlaceImages.AsNoTracking();
        IQueryable<Domain.Social.PostPlace> tagged = db.PostPlaces.AsNoTracking();
        if (ids is not null)
        {
            places = places.Where(p => ids.Contains(p.Id));
            images = images.Where(i => ids.Contains(i.PlaceId));
            tagged = tagged.Where(pp => ids.Contains(pp.PlaceId));
        }

        var rows = await places
            .Select(p => new { p.Id, p.Name, CategoryCode = p.Category.Code, p.CoverImageUrl, p.CoverKind, p.CoverAttribution, p.CoverSourceUrl })
            .ToListAsync(ct);
        if (rows.Count == 0) return 0;

        var official = (await images.OrderBy(i => i.DisplayOrder).ThenBy(i => i.CreatedAt).ToListAsync(ct))
            .GroupBy(i => i.PlaceId).ToDictionary(g => g.Key, g => g.First());

        // Only public posts that are not deleted (query filter) nor hidden by an admin; newest post first.
        var postPhotos = (await (from pp in tagged
                                 join post in db.Posts on pp.PostId equals post.Id
                                 join img in db.PostImages on post.Id equals img.PostId
                                 where post.Visibility == Visibility.Public && !post.IsHidden
                                 orderby post.CreatedAt descending, img.Order
                                 select new { pp.PlaceId, img.Url }).ToListAsync(ct))
            .GroupBy(x => x.PlaceId).ToDictionary(g => g.Key, g => g.First().Url);

        var changes = new List<(Guid Id, PlaceCover Cover)>();
        foreach (var r in rows)
        {
            var cover = PlaceCover.Choose(official.GetValueOrDefault(r.Id), postPhotos.GetValueOrDefault(r.Id),
                Matcher.Match(r.CategoryCode, r.Name, r.Id));
            if (cover != new PlaceCover(r.CoverImageUrl, r.CoverKind, r.CoverAttribution, r.CoverSourceUrl))
                changes.Add((r.Id, cover));
        }

        // Many places share one illustration: one UPDATE per cover and chunk instead of one per place.
        foreach (var group in changes.GroupBy(c => c.Cover))
        {
            var cover = group.Key;
            foreach (var chunk in group.Select(c => c.Id).Chunk(ChunkSize))
                await db.Places.Where(p => chunk.Contains(p.Id)).ExecuteUpdateAsync(s => s
                    .SetProperty(p => p.CoverImageUrl, cover.Url)
                    .SetProperty(p => p.CoverKind, cover.Kind)
                    .SetProperty(p => p.CoverAttribution, cover.Attribution)
                    .SetProperty(p => p.CoverSourceUrl, cover.SourceUrl), ct);
        }
        return changes.Count;
    }
}
