using ForensicGraph.Domain.CrimeEvents;

namespace ForensicGraph.Application.CrimeEvents;

/// <summary>
/// Persistence contract for <see cref="CrimeEvent"/>.
/// The application layer depends only on this interface; the EF Core-backed implementation
/// lives in <c>ForensicGraph.Infrastructure</c>.
/// </summary>
public interface ICrimeEventRepository
{
    /// <summary>Loads an event without navigations — cheapest read.</summary>
    Task<CrimeEvent?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Loads an event with its <c>Persons</c> and <c>OutgoingLinks</c> populated.</summary>
    Task<CrimeEvent?> GetByIdWithDetailsAsync(Guid id, CancellationToken cancellationToken);

    Task<(IReadOnlyList<CrimeEvent> Items, int TotalCount)> ListAsync(
        CrimeEventListQuery query,
        CancellationToken cancellationToken);

    /// <summary>
    /// Returns map markers for events with coordinates matching <paramref name="query"/>,
    /// newest first, at most <paramref name="take"/> of them.
    /// </summary>
    Task<IReadOnlyList<MapPointDto>> ListMapPointsAsync(
        MapPointsQuery query,
        int take,
        CancellationToken cancellationToken);

    /// <summary>
    /// Returns a title lookup for the given event ids — used by the mapping layer to
    /// denormalise link targets without a second round-trip per link.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, string>> GetTitlesAsync(
        IEnumerable<Guid> ids,
        CancellationToken cancellationToken);

    Task AddAsync(CrimeEvent entity, CancellationToken cancellationToken);

    Task UpdateAsync(CrimeEvent entity, CancellationToken cancellationToken);

    Task RemoveAsync(CrimeEvent entity, CancellationToken cancellationToken);

    Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken);

    Task AddPersonAssignmentAsync(EventPerson assignment, CancellationToken cancellationToken);

    Task RemovePersonAssignmentAsync(
        Guid crimeEventId,
        Guid personId,
        EventRole role,
        CancellationToken cancellationToken);

    Task AddLinkAsync(EventLink link, CancellationToken cancellationToken);

    /// <summary>
    /// Returns every link whose <c>ToEventId</c> equals the given id — i.e. the
    /// set of "incoming" edges pointing at this event. Used so the event
    /// detail projection can surface links that were created by the peer side.
    /// </summary>
    Task<IReadOnlyList<EventLink>> GetIncomingLinksAsync(
        Guid toEventId,
        CancellationToken cancellationToken);

    Task RemoveLinkAsync(
        Guid fromEventId,
        Guid toEventId,
        CancellationToken cancellationToken);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken);
}
