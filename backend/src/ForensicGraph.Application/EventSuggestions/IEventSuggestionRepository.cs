using ForensicGraph.Domain.CrimeEvents;

namespace ForensicGraph.Application.EventSuggestions;

/// <summary>A stored suggestion with the other event's summary, read for one event.</summary>
public sealed record EventSuggestionRow(
    Guid OtherEventId,
    string Title,
    EventType EventType,
    DateTime OccurredAt,
    string? Address,
    double Probability,
    string Explanation);

/// <summary>
/// Reads the suggestions written by the batch job and stores dismissals. Pairs that are
/// linked or dismissed are left out when reading, whatever the job stored.
/// </summary>
public interface IEventSuggestionRepository
{
    /// <summary>Suggestions involving the event with at least <paramref name="minProbability"/>, best first.</summary>
    Task<IReadOnlyList<EventSuggestionRow>> ForEventAsync(
        Guid eventId, double minProbability, int limit, CancellationToken cancellationToken);

    /// <summary>Suggestions between events of the set, best first.</summary>
    Task<IReadOnlyList<EventLinkSuggestion>> BetweenAsync(
        IReadOnlyCollection<Guid> eventIds, double minProbability, int limit, CancellationToken cancellationToken);

    Task<EventLinkModelRun?> LatestRunAsync(CancellationToken cancellationToken);

    /// <summary>Whether the events are linked in either direction.</summary>
    Task<bool> LinkedAsync(Guid eventId, Guid otherEventId, CancellationToken cancellationToken);

    Task<DismissedEventSuggestion?> GetDismissalAsync(Guid eventId, Guid otherEventId, CancellationToken cancellationToken);

    Task AddDismissalAsync(DismissedEventSuggestion dismissal, CancellationToken cancellationToken);

    Task RemoveDismissalAsync(DismissedEventSuggestion dismissal, CancellationToken cancellationToken);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken);
}
