using NetTopologySuite.Geometries;
using TourV.Domain.Common;

namespace TourV.Domain.Places;

/// <summary>
/// One of the 34 provinces/cities (administrative units in force since 1 July 2025).
/// Boundary is a geography polygon (SRID 4326), null until the GeoJSON boundaries are imported.
/// </summary>
public class Province : LookupEntity
{
    public string Name { get; set; } = string.Empty;
    /// <summary>Official two-digit administrative code, e.g. "01" for Hà Nội.</summary>
    public string Code { get; set; } = string.Empty;
    public Geometry? Boundary { get; set; }
}
