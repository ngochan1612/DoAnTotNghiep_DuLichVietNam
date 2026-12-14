using TourV.Domain.Common;

namespace TourV.Domain.Places;

public class Category : LookupEntity
{
    public string Name { get; set; } = string.Empty;
    /// <summary>Stable English slug used by code and the OSM import mapping, e.g. "cafe".</summary>
    public string Code { get; set; } = string.Empty;
    public int DisplayOrder { get; set; }
    /// <summary>Emergency facility (hospital, police...): used by the emergency directory (AT03), hidden from place search.</summary>
    public bool IsEmergency { get; set; }
}
