using ForensicGraph.Application.Locations;
using ForensicGraph.Domain.Locations;
using ForensicGraph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ForensicGraph.Infrastructure.Locations;

/// <summary>EF Core-backed implementation of <see cref="ILocationRepository"/>.</summary>
public sealed class LocationRepository : ILocationRepository
{
    private readonly ForensicGraphDbContext _db;

    public LocationRepository(ForensicGraphDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<Location>> FindInBoxAsync(GeoBox box, CancellationToken cancellationToken)
    {
        return await _db.Locations
            .Where(l => l.Latitude >= box.MinLatitude && l.Latitude <= box.MaxLatitude
                && l.Longitude >= box.MinLongitude && l.Longitude <= box.MaxLongitude)
            .ToListAsync(cancellationToken);
    }

    public Task<Location?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        return _db.Locations.FirstOrDefaultAsync(l => l.Id == id, cancellationToken);
    }

    public Task<bool> HasOtherEventsAsync(Guid locationId, Guid exceptEventId, CancellationToken cancellationToken)
    {
        return _db.CrimeEvents.AnyAsync(
            e => e.LocationId == locationId && e.Id != exceptEventId,
            cancellationToken);
    }

    public async Task AddAsync(Location location, CancellationToken cancellationToken)
    {
        await _db.Locations.AddAsync(location, cancellationToken);
    }

    public Task RemoveAsync(Location location, CancellationToken cancellationToken)
    {
        _db.Locations.Remove(location);
        return Task.CompletedTask;
    }
}
