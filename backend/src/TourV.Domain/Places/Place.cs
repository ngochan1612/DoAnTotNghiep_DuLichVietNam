using NetTopologySuite.Geometries;
using TourV.Domain.Common;

namespace TourV.Domain.Places;

public enum PlaceStatus { Pending = 0, Approved = 1, Rejected = 2 }

public enum PlaceSource { Osm = 0, Manual = 1, User = 2 }

/// <summary>
/// Where the cover photo of a place comes from (chốt 04/12/2026). A higher value is closer to the real place:
/// an official photo, else the newest photo of a public post about the place, else a licensed illustration
/// matched to the kind of place (always labelled "Ảnh minh họa" in the app).
/// </summary>
public enum PlaceCoverKind : byte { None = 0, Illustration = 1, Post = 2, Official = 3 }

public class Place : Entity, ISoftDelete
{
    public const int NameMaxLength = 200;
    public const int DescriptionMaxLength = 4000;
    public const int AddressMaxLength = 300;

    public string Name { get; set; } = string.Empty;
    /// <summary>Name without diacritics, lower case (see TextNormalizer). Used by the search.</summary>
    public string SearchName { get; set; } = string.Empty;
    /// <summary>
    /// Other names in search form, separated by " | " (OSM alt_name, old_name, name:en...), e.g. "ho guom" for Hồ Hoàn Kiếm.
    /// Searched like SearchName; SearchName stays the single official name used for exact matches.
    /// </summary>
    public string? SearchAliases { get; set; }
    public string? Description { get; set; }
    public string? Address { get; set; }
    /// <summary>Address in search form (no diacritics, "đ" -> "d"), kept in step with Address when the place is saved.</summary>
    public string? SearchAddress { get; set; }
    /// <summary>geography Point, SRID 4326. X = longitude, Y = latitude.</summary>
    public Point Location { get; set; } = null!;

    public int? ProvinceId { get; set; }
    public Province? Province { get; set; }
    public int CategoryId { get; set; }
    public Category Category { get; set; } = null!;

    /// <summary>Structured weekly hours as JSON (WeeklyOpeningHours.ToJson()).</summary>
    public string? OpeningHours { get; set; }
    /// <summary>Opening hours as written in OSM syntax, e.g. "Mo-Su 07:00-17:00".</summary>
    public string? OpeningHoursText { get; set; }
    public bool IsOutdoor { get; set; }
    /// <summary>Phone number from OSM, kept for emergency facilities (AT03).</summary>
    public string? Phone { get; set; }

    public PlaceStatus Status { get; set; }
    public PlaceSource Source { get; set; }
    /// <summary>"node/123", "way/456" or "relation/789". Unique, used to make the OSM import idempotent.</summary>
    public string? OsmId { get; set; }
    /// <summary>Set when an admin edits an imported place, so a new OSM import does not overwrite the edit.</summary>
    public bool IsManuallyEdited { get; set; }
    public Guid? CreatedByUserId { get; set; }
    /// <summary>Admin note when a proposal is rejected.</summary>
    public string? ModerationNote { get; set; }
    public DateTime? ModeratedAt { get; set; }

    /// <summary>Denormalised review aggregate, refreshed whenever a review changes.</summary>
    public int RatingCount { get; set; }
    public double RatingAverage { get; set; }

    public bool IsDeleted { get; set; }

    /// <summary>Denormalised cover photo, refreshed by PlaceCoverService (see PlaceCoverKind).</summary>
    public string? CoverImageUrl { get; set; }
    public PlaceCoverKind CoverKind { get; set; }
    /// <summary>Credit of the cover (author and licence of an official photo or illustration); null for a post photo.</summary>
    public string? CoverAttribution { get; set; }
    /// <summary>Page of the original file (licence and author); null for a post photo.</summary>
    public string? CoverSourceUrl { get; set; }

    public List<PlaceImage> Images { get; set; } = [];
    public List<PlaceTag> Tags { get; set; } = [];

    public const int SearchAliasesMaxLength = 400;

    public void SetName(string name)
    {
        Name = name.Trim();
        SearchName = TextNormalizer.ForSearch(Name);
    }

    /// <summary>Stores the other names in search form, without duplicates or the official name; null when there is none.</summary>
    public void SetAliases(IEnumerable<string?> names)
    {
        var parts = new List<string>();
        var length = 0;
        foreach (var key in names.Select(TextNormalizer.ForSearch).Where(k => k.Length >= 2 && k != SearchName).Distinct())
        {
            var added = (parts.Count == 0 ? 0 : 3) + key.Length;
            if (length + added > SearchAliasesMaxLength) break;
            parts.Add(key);
            length += added;
        }
        SearchAliases = parts.Count == 0 ? null : string.Join(" | ", parts);
    }

    public bool IsVisible => Status == PlaceStatus.Approved && !IsDeleted;
}

public class PlaceImage : Entity
{
    public Guid PlaceId { get; set; }
    public string Url { get; set; } = string.Empty;
    /// <summary>Credit shown under the image, e.g. "Wikimedia Commons".</summary>
    public string? Attribution { get; set; }
    /// <summary>Page of the original file (license and author).</summary>
    public string? SourceUrl { get; set; }
    public int DisplayOrder { get; set; }
}

public class Tag : LookupEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int DisplayOrder { get; set; }
}

public class PlaceTag
{
    public Guid PlaceId { get; set; }
    public int TagId { get; set; }
    public Tag Tag { get; set; } = null!;
}

public class Review : Entity
{
    public const int ContentMaxLength = 2000;

    public Guid PlaceId { get; set; }
    public Place Place { get; set; } = null!;
    public Guid UserId { get; set; }
    /// <summary>1 to 5 stars.</summary>
    public int Rating { get; set; }
    public string? Content { get; set; }
}

/// <summary>DD06: which information of a place a user says is wrong.</summary>
public enum PlaceInfoField : byte { Name = 0, Address = 1, Location = 2, OpeningHours = 3, Category = 4, Closed = 5, Other = 9 }

public enum PlaceInfoReportStatus : byte { Pending = 0, Fixed = 1, Dismissed = 2 }

/// <summary>DD06: a user reports wrong information about a place; handled in the admin moderation queue (QT03/QT04).</summary>
public class PlaceInfoReport : Entity
{
    public const int DetailsMaxLength = 1000;

    public Guid PlaceId { get; set; }
    public Guid UserId { get; set; }
    public PlaceInfoField Field { get; set; }
    public string? Details { get; set; }
    public PlaceInfoReportStatus Status { get; set; }
    public DateTime? ResolvedAt { get; set; }
}
