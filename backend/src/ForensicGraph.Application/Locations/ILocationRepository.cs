using ForensicGraph.Domain.Locations;

namespace ForensicGraph.Application.Locations;

/// <summary>
/// Persistence contract for <see cref="Location"/>. Implementations share the unit of
/// work with <see cref="CrimeEvents.ICrimeEventRepository"/>, so changes made here are
/// committed by the same <c>SaveChangesAsync</c> call as the event that caused them.
/// </summary>
public interface ILocationRepository
{
    /// <summary>Locations whose coordinates fall inside the box (bounds inclusive).</summary>
    Task<IReadOnlyList<Location>> FindInBoxAsync(GeoBox box, CancellationToken cancellationToken);

    Task<Location?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Whether any event other than <paramref name="exceptEventId"/> is attached to the location.</summary>
    Task<bool> HasOtherEventsAsync(Guid locationId, Guid exceptEventId, CancellationToken cancellationToken);

    Task AddAsync(Location location, CancellationToken cancellationToken);

    Task RemoveAsync(Location location, CancellationToken cancellationToken);
}
