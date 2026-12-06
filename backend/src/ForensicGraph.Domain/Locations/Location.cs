namespace ForensicGraph.Domain.Locations;

/// <summary>
/// A place where crime events happened: the <c>Location</c> node of the graph,
/// joined to events by the <c>EVENT_LOCATED_AT</c> relationship
/// (<c>CrimeEvent.LocationId</c>). Events keep their own exact coordinates; an
/// event is attached to the nearest location within <see cref="MatchRadiusMeters"/>,
/// or a new location is created at the event's coordinates.
/// The coordinates are fixed at creation, so a location does not drift as events
/// are added, and an event never ends up further than the radius from it.
/// </summary>
public sealed class Location
{
    public const double MatchRadiusMeters = 50;
    public const int AddressMaxLength = 500;

    public Guid Id { get; private set; }
    public double Latitude { get; private set; }
    public double Longitude { get; private set; }

    /// <summary>Address of the event that created the location, for display.</summary>
    public string? Address { get; private set; }

    public DateTime CreatedAt { get; private set; }

    private Location()
    {
    }

    public static Location Create(Guid id, double latitude, double longitude, string? address, DateTime nowUtc)
    {
        if (latitude is < -90 or > 90)
        {
            throw new ArgumentOutOfRangeException(nameof(latitude), latitude, "Latitude must be in [-90, 90].");
        }

        if (longitude is < -180 or > 180)
        {
            throw new ArgumentOutOfRangeException(nameof(longitude), longitude, "Longitude must be in [-180, 180].");
        }

        var trimmed = string.IsNullOrWhiteSpace(address) ? null : address.Trim();
        if (trimmed is { Length: > AddressMaxLength })
        {
            throw new ArgumentException($"Address must be at most {AddressMaxLength} characters.", nameof(address));
        }

        return new Location
        {
            Id = id,
            Latitude = latitude,
            Longitude = longitude,
            Address = trimmed,
            CreatedAt = nowUtc.Kind switch
            {
                DateTimeKind.Utc => nowUtc,
                DateTimeKind.Local => nowUtc.ToUniversalTime(),
                _ => throw new ArgumentException("nowUtc must be a UTC DateTime.", nameof(nowUtc)),
            },
        };
    }

    public double DistanceMetersTo(double latitude, double longitude) =>
        GeoMath.HaversineMeters(Latitude, Longitude, latitude, longitude);

    /// <summary>
    /// The candidate closest to the point if it lies within <see cref="MatchRadiusMeters"/>,
    /// otherwise <c>null</c>. Equal distances go to the older location.
    /// </summary>
    public static Location? FindNearest(IEnumerable<Location> candidates, double latitude, double longitude)
    {
        return candidates
            .Select(l => (Location: l, Distance: l.DistanceMetersTo(latitude, longitude)))
            .Where(c => c.Distance <= MatchRadiusMeters)
            .OrderBy(c => c.Distance)
            .ThenBy(c => c.Location.CreatedAt)
            .Select(c => c.Location)
            .FirstOrDefault();
    }
}
