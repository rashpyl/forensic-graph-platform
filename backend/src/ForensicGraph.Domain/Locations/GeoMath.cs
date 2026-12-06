namespace ForensicGraph.Domain.Locations;

/// <summary>
/// Distances on the Earth's surface without a spatial database extension.
/// A <see cref="GeoBox"/> narrows candidates with a cheap range query; the exact
/// distance is then computed with the haversine formula for the few that remain.
/// </summary>
public static class GeoMath
{
    /// <summary>Mean Earth radius (IUGG), in metres.</summary>
    public const double EarthRadiusMeters = 6_371_008.8;

    /// <summary>Great-circle distance between two points, in metres.</summary>
    public static double HaversineMeters(double latitude1, double longitude1, double latitude2, double longitude2)
    {
        var phi1 = ToRadians(latitude1);
        var phi2 = ToRadians(latitude2);
        var deltaPhi = ToRadians(latitude2 - latitude1);
        var deltaLambda = ToRadians(longitude2 - longitude1);

        var a = Math.Pow(Math.Sin(deltaPhi / 2), 2)
              + Math.Cos(phi1) * Math.Cos(phi2) * Math.Pow(Math.Sin(deltaLambda / 2), 2);
        return 2 * EarthRadiusMeters * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }

    /// <summary>
    /// The smallest latitude/longitude rectangle that contains every point within
    /// <paramref name="radiusMeters"/> of the centre. Near a pole or the ±180° meridian
    /// the longitude range is widened to the full circle instead of wrapping around.
    /// </summary>
    public static GeoBox BoundingBox(double latitude, double longitude, double radiusMeters)
    {
        var angular = radiusMeters / EarthRadiusMeters;
        var deltaLatitude = ToDegrees(angular);
        var minLatitude = latitude - deltaLatitude;
        var maxLatitude = latitude + deltaLatitude;

        var sinAngular = Math.Sin(angular);
        var cosLatitude = Math.Cos(ToRadians(latitude));
        if (minLatitude <= -90 || maxLatitude >= 90 || sinAngular >= cosLatitude)
        {
            return new GeoBox(Math.Max(minLatitude, -90), Math.Min(maxLatitude, 90), -180, 180);
        }

        var deltaLongitude = ToDegrees(Math.Asin(sinAngular / cosLatitude));
        var minLongitude = longitude - deltaLongitude;
        var maxLongitude = longitude + deltaLongitude;
        if (minLongitude < -180 || maxLongitude > 180)
        {
            return new GeoBox(minLatitude, maxLatitude, -180, 180);
        }

        return new GeoBox(minLatitude, maxLatitude, minLongitude, maxLongitude);
    }

    private static double ToRadians(double degrees) => degrees * Math.PI / 180;

    private static double ToDegrees(double radians) => radians * 180 / Math.PI;
}

/// <summary>An axis-aligned latitude/longitude rectangle, bounds inclusive.</summary>
public readonly record struct GeoBox(
    double MinLatitude,
    double MaxLatitude,
    double MinLongitude,
    double MaxLongitude);
