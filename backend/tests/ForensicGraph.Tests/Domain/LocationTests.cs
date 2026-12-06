using ForensicGraph.Domain.Locations;

namespace ForensicGraph.Tests.Domain;

public class LocationTests
{
    private static readonly DateTime NowUtc = new(2026, 4, 12, 14, 51, 0, DateTimeKind.Utc);

    [Fact]
    public void Haversine_matches_known_distance()
    {
        // Prague Old Town Square → Prague Castle: ≈ 1.55 km great-circle.
        var meters = GeoMath.HaversineMeters(50.0875, 14.4213, 50.0909, 14.4005);

        Assert.InRange(meters, 1_500, 1_600);
    }

    [Theory]
    [InlineData(50.0, 14.0)]
    [InlineData(-33.9, 18.4)]
    [InlineData(89.9999, 0.0)]
    [InlineData(51.0, 179.9999)]
    public void BoundingBox_contains_every_point_of_the_radius(double latitude, double longitude)
    {
        var box = GeoMath.BoundingBox(latitude, longitude, Location.MatchRadiusMeters);

        for (var bearing = 0; bearing < 360; bearing += 15)
        {
            var (lat, lon) = PointAt(latitude, longitude, bearing, Location.MatchRadiusMeters * 0.999);
            Assert.InRange(lat, box.MinLatitude, box.MaxLatitude);
            Assert.InRange(lon, box.MinLongitude, box.MaxLongitude);
        }
    }

    [Fact]
    public void FindNearest_returns_closest_location_within_radius()
    {
        var far = Location.Create(Guid.NewGuid(), 50.0004, 14.0, null, NowUtc);  // ≈ 44 m
        var near = Location.Create(Guid.NewGuid(), 50.0002, 14.0, null, NowUtc); // ≈ 22 m

        var found = Location.FindNearest(new[] { far, near }, 50.0, 14.0);

        Assert.Same(near, found);
    }

    [Fact]
    public void FindNearest_ignores_locations_beyond_radius()
    {
        var beyond = Location.Create(Guid.NewGuid(), 50.0005, 14.0, null, NowUtc); // ≈ 56 m

        Assert.Null(Location.FindNearest(new[] { beyond }, 50.0, 14.0));
    }

    [Fact]
    public void FindNearest_matches_across_the_antimeridian()
    {
        var east = Location.Create(Guid.NewGuid(), 51.0, 179.9999, null, NowUtc);

        Assert.Same(east, Location.FindNearest(new[] { east }, 51.0, -179.9999));
    }

    /// <summary>Destination point on a sphere, for generating points on the circle.</summary>
    private static (double Latitude, double Longitude) PointAt(double latitude, double longitude, double bearingDegrees, double meters)
    {
        var d = meters / GeoMath.EarthRadiusMeters;
        var phi1 = latitude * Math.PI / 180;
        var lambda1 = longitude * Math.PI / 180;
        var theta = bearingDegrees * Math.PI / 180;
        var phi2 = Math.Asin(Math.Sin(phi1) * Math.Cos(d) + Math.Cos(phi1) * Math.Sin(d) * Math.Cos(theta));
        var lambda2 = lambda1 + Math.Atan2(
            Math.Sin(theta) * Math.Sin(d) * Math.Cos(phi1),
            Math.Cos(d) - Math.Sin(phi1) * Math.Sin(phi2));
        var lon = (lambda2 * 180 / Math.PI + 540) % 360 - 180;
        return (phi2 * 180 / Math.PI, lon);
    }
}
