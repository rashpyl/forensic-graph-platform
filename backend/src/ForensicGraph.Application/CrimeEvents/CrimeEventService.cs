using ForensicGraph.Application.Common;
using ForensicGraph.Application.Locations;
using ForensicGraph.Application.Persons;
using ForensicGraph.Domain.CrimeEvents;
using ForensicGraph.Domain.Locations;
using ForensicGraph.Domain.Persons;

namespace ForensicGraph.Application.CrimeEvents;

/// <summary>
/// Orchestrates crime-event use cases: list, get, create, update, delete,
/// assign / unassign a <see cref="Person"/>, and link / unlink to another
/// <see cref="CrimeEvent"/>. Depends only on
/// <see cref="ICrimeEventRepository"/> / <see cref="IPersonRepository"/> /
/// <see cref="ILocationRepository"/> for persistence and <see cref="TimeProvider"/>
/// for server-managed timestamps.
/// Events with coordinates are kept attached to a <see cref="Location"/> by the
/// 50 m rule; a location is deleted as soon as its last event leaves it.
/// </summary>
public sealed class CrimeEventService
{
    private readonly ICrimeEventRepository _repository;
    private readonly IPersonRepository _personRepository;
    private readonly ILocationRepository _locationRepository;
    private readonly TimeProvider _timeProvider;

    public CrimeEventService(
        ICrimeEventRepository repository,
        IPersonRepository personRepository,
        ILocationRepository locationRepository,
        TimeProvider timeProvider)
    {
        _repository = repository;
        _personRepository = personRepository;
        _locationRepository = locationRepository;
        _timeProvider = timeProvider;
    }

    public async Task<PagedResult<CrimeEventDto>> ListAsync(
        CrimeEventListQuery query,
        CancellationToken cancellationToken)
    {
        var normalized = query.Normalize();
        var (items, total) = await _repository.ListAsync(normalized, cancellationToken);
        var dtos = items.Select(e => e.ToDto()).ToList();
        return new PagedResult<CrimeEventDto>(dtos, total, normalized.Page, normalized.PageSize);
    }

    /// <summary>
    /// Returns every geolocated event matching <paramref name="query"/> as a map marker,
    /// newest first. Above <see cref="MapPointsQuery.MaxPoints"/> only the newest are returned
    /// and the result is flagged as truncated.
    /// </summary>
    public async Task<MapPointsResult> ListMapPointsAsync(
        MapPointsQuery query,
        CancellationToken cancellationToken)
    {
        // One extra row tells whether anything was cut off without a separate COUNT.
        var points = await _repository.ListMapPointsAsync(query, MapPointsQuery.MaxPoints + 1, cancellationToken);
        var truncated = points.Count > MapPointsQuery.MaxPoints;
        return new MapPointsResult(truncated ? points.Take(MapPointsQuery.MaxPoints).ToList() : points, truncated);
    }

    public async Task<CrimeEventDto> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        // Persons and outgoing links come with the event; incoming links need a separate
        // query because they are found through ToEventId.
        var entity = await _repository.GetByIdWithDetailsAsync(id, cancellationToken)
            ?? throw new NotFoundException(nameof(CrimeEvent), id);

        var incomingLinks = await _repository.GetIncomingLinksAsync(id, cancellationToken);

        var personIds = entity.Persons.Select(ep => ep.PersonId).Distinct().ToArray();
        var relatedEventIds = entity.OutgoingLinks
            .Select(l => l.ToEventId)
            .Concat(incomingLinks.Select(l => l.FromEventId))
            .Distinct()
            .ToArray();

        var persons = personIds.Length == 0
            ? Array.Empty<Person>()
            : await _personRepository.GetManyAsync(personIds, cancellationToken);
        var personLookup = persons.ToDictionary(p => p.Id);

        // Titles of all related events in a single query, for the link list.
        IReadOnlyDictionary<Guid, string> titleLookup = relatedEventIds.Length == 0
            ? new Dictionary<Guid, string>()
            : await _repository.GetTitlesAsync(relatedEventIds, cancellationToken);

        return entity.ToDetailDto(personLookup, incomingLinks, titleLookup);
    }

    public async Task<CrimeEventDto> CreateAsync(
        CrimeEventWriteDto dto,
        CancellationToken cancellationToken)
    {
        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        var entity = CrimeEvent.Create(
            id: Guid.NewGuid(),
            title: dto.Title,
            eventType: dto.EventType ?? throw new ArgumentException("EventType must be provided.", nameof(dto)),
            description: dto.Description,
            address: dto.Address,
            occurredAt: dto.OccurredAt,
            severity: dto.Severity,
            latitude: dto.Latitude,
            longitude: dto.Longitude,
            nowUtc: nowUtc);

        await AttachToLocationAsync(entity, nowUtc, cancellationToken);
        await _repository.AddAsync(entity, cancellationToken);
        await _repository.SaveChangesAsync(cancellationToken);
        return entity.ToDto();
    }

    public async Task<CrimeEventDto> UpdateAsync(
        Guid id,
        CrimeEventWriteDto dto,
        CancellationToken cancellationToken)
    {
        var entity = await _repository.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException(nameof(CrimeEvent), id);

        if (dto.Version is { } expected && expected != entity.Version)
        {
            throw new ConflictException(
                "This event was changed by someone else after you opened it. Reload it and apply your changes again.");
        }

        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        var previousLocationId = entity.LocationId;
        dto.ApplyTo(entity, nowUtc);

        // Update clears the location when the coordinates change; the new point may
        // still be nearest to the old location, in which case it is kept.
        await AttachToLocationAsync(entity, nowUtc, cancellationToken);
        if (previousLocationId is { } oldId && oldId != entity.LocationId)
        {
            await RemoveLocationIfUnusedAsync(oldId, entity.Id, cancellationToken);
        }

        await _repository.UpdateAsync(entity, cancellationToken);
        await _repository.SaveChangesAsync(cancellationToken);
        return entity.ToDto();
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var entity = await _repository.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException(nameof(CrimeEvent), id);

        await _repository.RemoveAsync(entity, cancellationToken);
        if (entity.LocationId is { } locationId)
        {
            await RemoveLocationIfUnusedAsync(locationId, entity.Id, cancellationToken);
        }

        await _repository.SaveChangesAsync(cancellationToken);
    }

    public async Task AssignPersonAsync(
        Guid crimeEventId,
        Guid personId,
        EventRole role,
        CancellationToken cancellationToken)
    {
        var eventEntity = await _repository.GetByIdWithDetailsAsync(crimeEventId, cancellationToken)
            ?? throw new NotFoundException(nameof(CrimeEvent), crimeEventId);

        _ = await _personRepository.GetByIdAsync(personId, cancellationToken)
            ?? throw new NotFoundException(nameof(Person), personId);

        var alreadyAssigned = eventEntity.Persons.Any(ep =>
            ep.PersonId == personId && ep.Role == role);
        if (alreadyAssigned)
        {
            throw new ConflictException(
                $"Person '{personId}' is already assigned to event '{crimeEventId}' with role '{role}'.");
        }

        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        var assignment = EventPerson.Create(crimeEventId, personId, role, nowUtc);

        await _repository.AddPersonAssignmentAsync(assignment, cancellationToken);
        await _repository.SaveChangesAsync(cancellationToken);
    }

    public async Task UnassignPersonAsync(
        Guid crimeEventId,
        Guid personId,
        EventRole role,
        CancellationToken cancellationToken)
    {
        var eventEntity = await _repository.GetByIdWithDetailsAsync(crimeEventId, cancellationToken)
            ?? throw new NotFoundException(nameof(CrimeEvent), crimeEventId);

        var exists = eventEntity.Persons.Any(ep =>
            ep.PersonId == personId && ep.Role == role);
        if (!exists)
        {
            throw new NotFoundException(
                $"Person '{personId}' with role '{role}' is not assigned to event '{crimeEventId}'.");
        }

        await _repository.RemovePersonAssignmentAsync(crimeEventId, personId, role, cancellationToken);
        await _repository.SaveChangesAsync(cancellationToken);
    }

    public async Task LinkEventAsync(
        Guid fromEventId,
        Guid toEventId,
        string? note,
        CancellationToken cancellationToken)
    {
        if (fromEventId == toEventId)
        {
            throw new ConflictException("An event cannot be linked to itself.");
        }

        var fromEntity = await _repository.GetByIdWithDetailsAsync(fromEventId, cancellationToken)
            ?? throw new NotFoundException(nameof(CrimeEvent), fromEventId);

        var toExists = await _repository.ExistsAsync(toEventId, cancellationToken);
        if (!toExists)
        {
            throw new NotFoundException(nameof(CrimeEvent), toEventId);
        }

        // A link has no direction for the user, so B–A is the same link as A–B.
        var incomingLinks = await _repository.GetIncomingLinksAsync(fromEventId, cancellationToken);
        var alreadyLinked = fromEntity.OutgoingLinks.Any(l => l.ToEventId == toEventId)
            || incomingLinks.Any(l => l.FromEventId == toEventId);
        if (alreadyLinked)
        {
            throw new ConflictException(
                $"Events '{fromEventId}' and '{toEventId}' are already linked.");
        }

        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        var link = EventLink.Create(fromEventId, toEventId, note, nowUtc);

        await _repository.AddLinkAsync(link, cancellationToken);
        await _repository.SaveChangesAsync(cancellationToken);
    }

    public async Task UnlinkEventAsync(
        Guid fromEventId,
        Guid toEventId,
        CancellationToken cancellationToken)
    {
        var fromEntity = await _repository.GetByIdWithDetailsAsync(fromEventId, cancellationToken)
            ?? throw new NotFoundException(nameof(CrimeEvent), fromEventId);

        var exists = fromEntity.OutgoingLinks.Any(l => l.ToEventId == toEventId);
        if (!exists)
        {
            throw new NotFoundException(
                $"No link from event '{fromEventId}' to '{toEventId}' was found.");
        }

        await _repository.RemoveLinkAsync(fromEventId, toEventId, cancellationToken);
        await _repository.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Applies the 50 m rule to an event that has coordinates but no location yet:
    /// the nearest existing location within <see cref="Location.MatchRadiusMeters"/>
    /// is reused, otherwise a new one is created at the event's coordinates.
    /// Candidates are first narrowed by a bounding box, then measured with haversine.
    /// </summary>
    private async Task AttachToLocationAsync(CrimeEvent entity, DateTime nowUtc, CancellationToken cancellationToken)
    {
        if (entity.LocationId is not null || entity.Latitude is not { } latitude || entity.Longitude is not { } longitude)
        {
            return;
        }

        var box = GeoMath.BoundingBox(latitude, longitude, Location.MatchRadiusMeters);
        var candidates = await _locationRepository.FindInBoxAsync(box, cancellationToken);
        var location = Location.FindNearest(candidates, latitude, longitude);
        if (location is null)
        {
            location = Location.Create(Guid.NewGuid(), latitude, longitude, entity.Address, nowUtc);
            await _locationRepository.AddAsync(location, cancellationToken);
        }

        entity.AttachTo(location);
    }

    private async Task RemoveLocationIfUnusedAsync(Guid locationId, Guid leavingEventId, CancellationToken cancellationToken)
    {
        if (await _locationRepository.HasOtherEventsAsync(locationId, leavingEventId, cancellationToken))
        {
            return;
        }

        var location = await _locationRepository.GetByIdAsync(locationId, cancellationToken);
        if (location is not null)
        {
            await _locationRepository.RemoveAsync(location, cancellationToken);
        }
    }
}
