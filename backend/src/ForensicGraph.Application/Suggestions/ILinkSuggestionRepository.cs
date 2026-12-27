using ForensicGraph.Domain.Persons;

namespace ForensicGraph.Application.Suggestions;

/// <summary>
/// Reads the co-offending graph for <see cref="LinkSuggestionScorer"/> and stores
/// dismissed suggestions. Shares the unit of work with the other repositories.
/// </summary>
public interface ILinkSuggestionRepository
{
    /// <summary>
    /// Every edge of the given persons, from their side: recorded associations, and one row
    /// per event in which the person and another person were both Suspect or Perpetrator.
    /// </summary>
    Task<IReadOnlyList<PersonEdgeRow>> EdgesFromAsync(
        IReadOnlyCollection<Guid> personIds,
        CancellationToken cancellationToken);

    /// <summary>Dismissed pairs that involve any of the given persons, in stored order.</summary>
    Task<IReadOnlySet<(Guid A, Guid B)>> DismissedPairsAsync(
        IReadOnlyCollection<Guid> personIds,
        CancellationToken cancellationToken);

    /// <summary>The dismissal of a pair, in either order, or null.</summary>
    Task<DismissedSuggestion?> GetDismissalAsync(Guid personId, Guid otherPersonId, CancellationToken cancellationToken);

    Task AddDismissalAsync(DismissedSuggestion dismissal, CancellationToken cancellationToken);

    Task RemoveDismissalAsync(DismissedSuggestion dismissal, CancellationToken cancellationToken);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken);
}
