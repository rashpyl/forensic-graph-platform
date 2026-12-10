using ForensicGraph.Application.Common;
using ForensicGraph.Domain.Locations;

namespace ForensicGraph.Application.Locations;

/// <summary>
/// Read-only use cases for <see cref="Location"/>. Locations are created and removed
/// only as a side effect of event changes (see <c>CrimeEventService</c>), so there
/// are no write operations here.
/// </summary>
public sealed class LocationService
{
    private readonly ILocationRepository _repository;

    public LocationService(ILocationRepository repository)
    {
        _repository = repository;
    }

    public async Task<LocationDto> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var (location, events) = await _repository.GetWithEventsAsync(id, cancellationToken)
            ?? throw new NotFoundException(nameof(Location), id);

        return new LocationDto
        {
            Id = location.Id,
            Latitude = location.Latitude,
            Longitude = location.Longitude,
            Address = location.Address,
            Events = events
                .OrderByDescending(e => e.OccurredAt)
                .ThenBy(e => e.Id)
                .Select(e => new LocationEventDto
                {
                    Id = e.Id,
                    Title = e.Title,
                    EventType = e.EventType,
                    OccurredAt = e.OccurredAt,
                    Severity = e.Severity,
                })
                .ToList(),
        };
    }
}
