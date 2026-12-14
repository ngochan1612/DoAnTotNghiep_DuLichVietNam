using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NetTopologySuite.Features;
using NetTopologySuite.IO.Converters;
using TourV.Domain.Places;
using TourV.Domain.Safety;
using TourV.Domain.Seasons;
using TourV.Domain.Users;
using TourV.Infrastructure.Persistence;
using TourV.Domain.Common;
using TourV.Application.Seasons;

namespace TourV.Infrastructure.Seed;

/// <summary>
/// Idempotent seed: roles, provinces and categories from /data/seed, province boundaries from
/// /data/seed/provinces.geojson when present, and a development admin account from configuration.
/// Safe to run on every start.
/// </summary>
public sealed class DataSeeder(
    AppDbContext db,
    RoleManager<Role> roles,
    UserManager<User> users,
    IConfiguration config,
    IHostEnvironment env,
    ILogger<DataSeeder> logger)
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public async Task SeedAsync(CancellationToken ct = default)
    {
        // Large province polygons and migrations can exceed the default 30 s on SQL Server Express.
        db.Database.SetCommandTimeout(TimeSpan.FromMinutes(5));
        await db.Database.MigrateAsync(ct);
        await SeedRolesAsync();

        var dir = DataPaths.FindSeedDirectory(config, env);
        if (dir is null)
        {
            logger.LogWarning("Seed folder data/seed not found (set Seed:DataPath). Provinces and categories were not seeded.");
        }
        else
        {
            await SeedProvincesAsync(dir, ct);
            await SeedCategoriesAsync(dir, ct);
            await SeedTagsAsync(dir, ct);
            await SeedHotlinesAsync(dir, ct);
            await SeedBoundariesAsync(dir, ct);
            if (config.GetValue("Seed:Seasons", true))
            {
                // the checked set first: the drafts it replaces are then left out
                var verified = await SeedVerifiedSeasonsAsync(dir, ct);
                await SeedSeasonsAsync(dir, verified, ct);
            }
        }

        await SeedAdminAsync();
        await BackfillUserSearchNamesAsync(ct);
        await BackfillPlaceSearchAddressesAsync(ct);
    }

    /// <summary>Places saved before the SearchAddress column existed (SaveChanges fills it whenever the address changes).</summary>
    private async Task BackfillPlaceSearchAddressesAsync(CancellationToken ct)
    {
        var places = await db.Places.Where(p => p.Address != null && p.Address != "" && p.SearchAddress == null).ToListAsync(ct);
        foreach (var p in places) db.Entry(p).Property(x => x.Address).IsModified = true;
        if (places.Count > 0) await db.SaveChangesAsync(ct);
    }

    /// <summary>Users created before the SearchName column existed (SaveChanges fills it for every saved user).</summary>
    private async Task BackfillUserSearchNamesAsync(CancellationToken ct)
    {
        var users = await db.Users.Where(u => u.SearchName == "").ToListAsync(ct);
        foreach (var u in users) db.Entry(u).Property(x => x.FullName).IsModified = true;
        if (users.Count > 0) await db.SaveChangesAsync(ct);
    }

    private async Task SeedRolesAsync()
    {
        foreach (var name in Roles.All)
            if (!await roles.RoleExistsAsync(name))
                await roles.CreateAsync(new Role(name));
    }

    private sealed record ProvinceSeed(int Id, string Code, string Name);
    private sealed record ProvinceFile(List<ProvinceSeed> Provinces);
    private sealed record CategorySeed(int Id, string Code, string Name, int DisplayOrder, bool IsEmergency = false);
    private sealed record CategoryFile(List<CategorySeed> Categories);
    private sealed record TagSeed(int Id, string Code, string Name, int DisplayOrder);
    private sealed record TagFile(List<TagSeed> Tags);

    private async Task SeedProvincesAsync(string dir, CancellationToken ct)
    {
        var file = await ReadAsync<ProvinceFile>(Path.Combine(dir, "provinces.json"), ct);
        var existing = await db.Provinces.ToDictionaryAsync(p => p.Id, ct);
        foreach (var s in file.Provinces)
        {
            if (!existing.TryGetValue(s.Id, out var p)) db.Provinces.Add(p = new Province { Id = s.Id });
            p.Code = s.Code;
            p.Name = s.Name;
        }
        await db.SaveChangesAsync(ct);
    }

    private async Task SeedCategoriesAsync(string dir, CancellationToken ct)
    {
        var file = await ReadAsync<CategoryFile>(Path.Combine(dir, "categories.json"), ct);
        var existing = await db.Categories.ToDictionaryAsync(c => c.Id, ct);
        foreach (var s in file.Categories)
        {
            if (!existing.TryGetValue(s.Id, out var c)) db.Categories.Add(c = new Category { Id = s.Id });
            c.Code = s.Code;
            c.Name = s.Name;
            c.DisplayOrder = s.DisplayOrder;
            c.IsEmergency = s.IsEmergency;
        }
        await db.SaveChangesAsync(ct);
    }

    private async Task SeedTagsAsync(string dir, CancellationToken ct)
    {
        var path = Path.Combine(dir, "tags.json");
        if (!File.Exists(path)) return;
        var file = await ReadAsync<TagFile>(path, ct);
        var existing = await db.Tags.ToDictionaryAsync(t => t.Id, ct);
        foreach (var s in file.Tags)
        {
            if (!existing.TryGetValue(s.Id, out var t)) db.Tags.Add(t = new Tag { Id = s.Id });
            t.Code = s.Code;
            t.Name = s.Name;
            t.DisplayOrder = s.DisplayOrder;
        }
        await db.SaveChangesAsync(ct);
    }

    private sealed record SeasonSeed(string Name, string Kind, int ProvinceId, int StartMonth, int EndMonth, string? Description, string? Tips,
        string? SourceUrl, List<string>? Places, string? SourceNote = null, List<string>? FormerNames = null);

    /// <summary>Source note of a season the admin has not edited yet (set by older versions of this seeder).</summary>
    public const string SeasonDraftNote = "Bản nháp, chưa đối chiếu nguồn: cần quản trị viên kiểm tra.";
    private sealed record SeasonFile(List<SeasonSeed> Seasons);

    /// <summary>
    /// P2 seasons from data/seed/seasons.json: a DRAFT to be checked by the admin (VerifiedAt stays null: a source to read is
    /// not a check). Added once (matched by name and province), never overwritten, so the admin's edits are kept. Two
    /// exceptions for rows the admin has not touched (source note still the draft note): a season renamed in the file
    /// (formerNames, e.g. "Mùa mưa bão miền Trung" -> "Mùa mưa bão Huế") is renamed instead of added twice, and its source
    /// note/URL are filled in. Places are linked by name keywords within the province. Turned off with Seed:Seasons=false.
    /// </summary>
    private async Task SeedSeasonsAsync(string dir, IReadOnlyList<Season> verified, CancellationToken ct)
    {
        var path = Path.Combine(dir, "seasons.json");
        if (!File.Exists(path)) return;
        var file = await ReadAsync<SeasonFile>(path, ct);
        var rows = await db.Seasons.ToListAsync(ct);
        var provinces = await db.Provinces.Select(p => p.Id).ToListAsync(ct);
        foreach (var s in file.Seasons)
        {
            if (!provinces.Contains(s.ProvinceId)) continue;
            // replaced by a season of tourv-seasons-seed.json (same province and kind, the draft name inside the checked one)
            var kind = Enum.Parse<SeasonKind>(s.Kind, ignoreCase: true);
            if (verified.Any(v => v.ProvinceId == s.ProvinceId && v.Kind == kind && SeasonSeedRules.SameSeason(s.Name, v.Name))) continue;
            var row = rows.FirstOrDefault(r => r.ProvinceId == s.ProvinceId && r.Name == s.Name)
                      ?? rows.FirstOrDefault(r => r.ProvinceId == s.ProvinceId && r.SourceNote == SeasonDraftNote && (s.FormerNames ?? []).Contains(r.Name));
            if (row is not null)
            {
                if (row.SourceNote == SeasonDraftNote && row.VerifiedAt is null)
                {
                    row.Name = s.Name;
                    row.SourceNote = s.SourceNote ?? SeasonDraftNote;
                    row.SourceUrl ??= s.SourceUrl;
                }
                continue;
            }
            var season = new Season
            {
                Name = s.Name, Kind = Enum.Parse<SeasonKind>(s.Kind, ignoreCase: true), ProvinceId = s.ProvinceId, StartMonth = s.StartMonth,
                EndMonth = s.EndMonth, Description = s.Description, Tips = s.Tips, SourceUrl = s.SourceUrl, IsActive = true,
                SourceNote = s.SourceNote ?? SeasonDraftNote,
            };
            foreach (var key in s.Places ?? [])
            {
                var ids = await db.Places
                    .Where(p => p.ProvinceId == s.ProvinceId && p.Status == PlaceStatus.Approved && !p.Category.IsEmergency && p.SearchName.Contains(key))
                    .OrderByDescending(p => p.RatingCount).Select(p => p.Id).Take(2).ToListAsync(ct);
                foreach (var id in ids.Where(id => season.Places.All(sp => sp.PlaceId != id)))
                    season.Places.Add(new SeasonPlace { SeasonId = season.Id, PlaceId = id });
            }
            db.Seasons.Add(season);
            rows.Add(season);
        }
        await db.SaveChangesAsync(ct);
    }

    private sealed record VerifiedSeasonSeed(string Name, int Kind, string ProvinceName, int StartMonth, int EndMonth, string? Description,
        string? Tips, string? CoverImageUrl, string? SourceUrl, string? SourceNote, DateTime? VerifiedAt, bool IsActive = true,
        List<string>? PlaceKeywords = null);
    private sealed record VerifiedSeasonFile(List<VerifiedSeasonSeed> Seasons);

    /// <summary>
    /// MU01: the checked season set of data/seed/tourv-seasons-seed.json (provided by the project owner: province by name,
    /// kind as a number, source and VerifiedAt filled in). Matched by name and province; a row is written only when it is
    /// new, still unverified (a draft of seasons.json, also under a shorter name such as "Mùa khô Phú Quốc") or still named
    /// "Mùa mưa bão miền Trung", so seeding again changes nothing and the admin's later edits are kept. Places whose name,
    /// other names or address contain a keyword (not a province name) in the season's province are linked (attractions,
    /// nature, culture; not food, cafés, lodging or emergency places) when the row is written or has no place yet.
    /// Returns the seasons of the file as they are in the database.
    /// </summary>
    private async Task<IReadOnlyList<Season>> SeedVerifiedSeasonsAsync(string dir, CancellationToken ct)
    {
        var path = Path.Combine(dir, "tourv-seasons-seed.json");
        if (!File.Exists(path)) return [];
        var file = await ReadAsync<VerifiedSeasonFile>(path, ct);
        var provinces = await db.Provinces.ToDictionaryAsync(p => p.Id, p => p.Name, ct);
        var rows = await db.Seasons.Include(s => s.Places).ToListAsync(ct);
        var result = new List<Season>();
        foreach (var s in file.Seasons)
        {
            var kind = (SeasonKind)s.Kind;
            if (SeasonSeedRules.ProvinceId(s.ProvinceName, provinces) is not { } provinceId || !Enum.IsDefined(kind))
            {
                logger.LogWarning("Season {Name} skipped: unknown province {Province} or kind {Kind}", s.Name, s.ProvinceName, s.Kind);
                continue;
            }
            var inProvince = rows.Where(r => r.ProvinceId == provinceId).ToList();
            var row = inProvince.FirstOrDefault(r => string.Equals(r.Name, s.Name, StringComparison.OrdinalIgnoreCase))
                      ?? inProvince.FirstOrDefault(r => r.Kind == SeasonKind.Hazard && kind == SeasonKind.Hazard && r.Name == SeasonSeedRules.FormerStormName)
                      ?? inProvince.FirstOrDefault(r => r.VerifiedAt is null && r.Kind == kind && SeasonSeedRules.SameSeason(r.Name, s.Name));
            var write = row is null || row.VerifiedAt is null || row.Name == SeasonSeedRules.FormerStormName;
            if (row is null)
            {
                row = new Season();
                db.Seasons.Add(row);
                rows.Add(row);
            }
            if (write)
            {
                row.Name = s.Name;
                row.Kind = kind;
                row.ProvinceId = provinceId;
                row.StartMonth = s.StartMonth;
                row.EndMonth = s.EndMonth;
                row.Description = s.Description;
                row.Tips = s.Tips;
                row.CoverImageUrl = s.CoverImageUrl;
                row.SourceUrl = s.SourceUrl;
                row.SourceNote = s.SourceNote;
                row.VerifiedAt = s.VerifiedAt is { } at ? DateTime.SpecifyKind(at.ToUniversalTime(), DateTimeKind.Utc) : null;
                row.IsActive = s.IsActive;
            }
            if (write || row.Places.Count == 0) await LinkSeasonPlacesAsync(row, s.PlaceKeywords ?? [], provinces, ct);
            result.Add(row);
        }
        await db.SaveChangesAsync(ct);
        return result;
    }

    private static readonly string[] NotSeasonPlaceCategories = ["food", "cafe", "lodging"];

    private async Task LinkSeasonPlacesAsync(Season season, IReadOnlyList<string> keywords, IReadOnlyDictionary<int, string> provinces,
        CancellationToken ct)
    {
        foreach (var keyword in keywords.Where(k => !SeasonSeedRules.IsProvinceName(k, provinces)))
        {
            if (season.Places.Count >= SeasonSeedRules.MaxPlaces) break;
            var key = TextNormalizer.ForSearch(keyword);
            if (key.Length == 0) continue;
            var ids = await db.Places
                .Where(p => p.ProvinceId == season.ProvinceId && p.Status == PlaceStatus.Approved && !p.IsDeleted && !p.Category.IsEmergency
                            && !NotSeasonPlaceCategories.Contains(p.Category.Code)
                            && (p.SearchName.Contains(key) || (p.SearchAliases != null && p.SearchAliases.Contains(key))
                                || (p.SearchAddress != null && p.SearchAddress.Contains(key))))
                .OrderByDescending(p => p.SearchName.Contains(key)).ThenByDescending(p => p.CoverKind).ThenByDescending(p => p.RatingCount)
                .Select(p => p.Id).Take(SeasonSeedRules.MaxPlacesPerKeyword).ToListAsync(ct);
            foreach (var id in ids.Where(id => season.Places.All(sp => sp.PlaceId != id)).Take(SeasonSeedRules.MaxPlaces - season.Places.Count))
                season.Places.Add(new SeasonPlace { SeasonId = season.Id, PlaceId = id });
        }
    }

    private sealed record HotlineSeed(string Name, string Number, string Type, int DisplayOrder, string? SourceUrl, int? ProvinceId);
    private sealed record HotlineFile(List<HotlineSeed> Hotlines);

    /// <summary>
    /// AT03: numbers from data/seed/hotlines.json. A row already in the table (same number, type and province, or same name and
    /// province after an admin edit) is left as the admin keeps it. Adding rows bumps the directory version so apps re-download.
    /// </summary>
    private async Task SeedHotlinesAsync(string dir, CancellationToken ct)
    {
        if (!await db.HotlineVersions.AnyAsync(ct))
            db.HotlineVersions.Add(new HotlineVersion { Id = 1, Version = 1, UpdatedAt = DateTime.UtcNow });
        var path = Path.Combine(dir, "hotlines.json");
        if (File.Exists(path))
        {
            var file = await ReadAsync<HotlineFile>(path, ct);
            var existing = await db.Hotlines.ToListAsync(ct);
            var added = 0;
            foreach (var s in file.Hotlines)
            {
                var type = Enum.Parse<HotlineType>(s.Type, ignoreCase: true);
                if (existing.Any(h => h.ProvinceId == s.ProvinceId && ((h.Number == s.Number && h.Type == type) || h.Name == s.Name))) continue;
                added++;
                db.Hotlines.Add(new Hotline
                {
                    Name = s.Name, Number = s.Number, Type = type, ProvinceId = s.ProvinceId, DisplayOrder = s.DisplayOrder,
                    SourceUrl = s.SourceUrl, IsActive = true,
                });
            }
            if (added > 0 && existing.Count > 0)
            {
                var version = db.HotlineVersions.Local.FirstOrDefault() ?? await db.HotlineVersions.FirstOrDefaultAsync(ct);
                if (version is not null) { version.Version++; version.UpdatedAt = DateTime.UtcNow; }
            }
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Optional GeoJSON FeatureCollection; each feature has a "code" property matching Province.Code.
    /// Only provinces without a boundary are filled, unless Seed:ReloadBoundaries is true.
    /// </summary>
    private async Task SeedBoundariesAsync(string dir, CancellationToken ct)
    {
        var path = Path.Combine(dir, "provinces.geojson");
        if (!File.Exists(path)) return;

        var reload = config.GetValue("Seed:ReloadBoundaries", false);
        var missing = await db.Provinces.Where(p => reload || p.Boundary == null).ToDictionaryAsync(p => p.Code, ct);
        if (missing.Count == 0) return;

        var options = new JsonSerializerOptions { Converters = { new GeoJsonConverterFactory(Geo.Factory) } };
        await using var stream = File.OpenRead(path);
        var features = await JsonSerializer.DeserializeAsync<FeatureCollection>(stream, options, ct) ?? new FeatureCollection();

        var updated = 0;
        foreach (var f in features)
        {
            var code = f.Attributes?.Exists("code") == true ? f.Attributes["code"]?.ToString() : null;
            if (code is null || !missing.TryGetValue(code, out var province) || f.Geometry is null) continue;
            var g = f.Geometry.IsValid ? f.Geometry : NetTopologySuite.Geometries.Utilities.GeometryFixer.Fix(f.Geometry);
            g = Geo.OrientForGeography(g);
            g.SRID = Geo.Srid;
            province.Boundary = g;
            updated++;
            await db.SaveChangesAsync(ct); // one province per command: large polygons are slow to validate
        }
        logger.LogInformation("Province boundaries loaded for {Count} provinces", updated);
    }

    private async Task SeedAdminAsync()
    {
        var email = config["Seed:AdminEmail"];
        var password = config["Seed:AdminPassword"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password)) return;
        if (await users.FindByEmailAsync(email) is not null) return;

        var admin = new User { UserName = email, Email = email, EmailConfirmed = true, FullName = "Quản trị viên" };
        var result = await users.CreateAsync(admin, password);
        if (!result.Succeeded)
        {
            logger.LogError("Could not create admin {Email}: {Errors}", email, string.Join("; ", result.Errors.Select(e => e.Description)));
            return;
        }
        await users.AddToRolesAsync(admin, new[] { Roles.User, Roles.Admin });
        logger.LogInformation("Admin account {Email} created", email);
    }

    private static async Task<T> ReadAsync<T>(string path, CancellationToken ct)
    {
        await using var stream = File.OpenRead(path);
        return await JsonSerializer.DeserializeAsync<T>(stream, Json, ct)
               ?? throw new InvalidDataException($"Empty seed file {path}");
    }
}
