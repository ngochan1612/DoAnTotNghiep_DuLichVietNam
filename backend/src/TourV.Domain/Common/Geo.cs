using NetTopologySuite;
using NetTopologySuite.Geometries;

namespace TourV.Domain.Common;

public static class Geo
{
    public const int Srid = 4326;
    private const double EarthRadiusMeters = 6_371_000;

    public static readonly GeometryFactory Factory =
        NtsGeometryServices.Instance.CreateGeometryFactory(Srid);

    /// <summary>NetTopologySuite: X is longitude, Y is latitude.</summary>
    public static Point Point(double latitude, double longitude) =>
        Factory.CreatePoint(new Coordinate(longitude, latitude));

    public static bool IsValidCoordinate(double latitude, double longitude) =>
        latitude is >= -90 and <= 90 && longitude is >= -180 and <= 180;

    /// <summary>Great-circle distance in meters (Haversine).</summary>
    public static double HaversineMeters(double lat1, double lng1, double lat2, double lng2)
    {
        static double Rad(double deg) => deg * Math.PI / 180;
        var dLat = Rad(lat2 - lat1);
        var dLng = Rad(lng2 - lng1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Sin(dLng / 2) * Math.Sin(dLng / 2);
        return 2 * EarthRadiusMeters * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }

    public static double HaversineMeters(Point a, Point b) => HaversineMeters(a.Y, a.X, b.Y, b.X);

    /// <summary>
    /// SQL Server geography uses the left-hand rule: the exterior ring must be counter-clockwise
    /// and holes clockwise, otherwise the polygon means "the whole world minus this area".
    /// GeoJSON files do not always follow that, so fix the orientation before saving.
    /// </summary>
    public static Geometry OrientForGeography(Geometry geometry) => geometry switch
    {
        Polygon p => Orient(p),
        MultiPolygon mp => Factory.CreateMultiPolygon(mp.Geometries.Cast<Polygon>().Select(Orient).ToArray()),
        _ => geometry,
    };

    private static Polygon Orient(Polygon p)
    {
        var shell = p.Shell.IsCCW ? p.Shell : (LinearRing)p.Shell.Reverse();
        var holes = p.Holes.Select(h => h.IsCCW ? (LinearRing)h.Reverse() : h).ToArray();
        return Factory.CreatePolygon(shell, holes);
    }
}
