using ForensicGraph.Application.Suggestions;
using ForensicGraph.Domain.Persons;
using ForensicGraph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ForensicGraph.Infrastructure.Suggestions;

/// <summary>
/// EF Core-backed <see cref="ILinkSuggestionRepository"/>. The co-offending edges are a
/// self-join of <c>event_persons</c> on the event, restricted to the offender roles; both
/// sides use the <c>person_id</c> and <c>crime_event_id</c> indexes.
/// </summary>
public sealed class LinkSuggestionRepository : ILinkSuggestionRepository
{
    private readonly ForensicGraphDbContext _db;

    public LinkSuggestionRepository(ForensicGraphDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<PersonEdgeRow>> EdgesFromAsync(
        IReadOnlyCollection<Guid> personIds,
        CancellationToken cancellationToken)
    {
        var ids = personIds.Distinct().ToArray();
        if (ids.Length == 0)
        {
            return Array.Empty<PersonEdgeRow>();
        }

        var associations = await _db.PersonAssociations
            .AsNoTracking()
            .Where(a => ids.Contains(a.PersonAId) || ids.Contains(a.PersonBId))
            .Select(a => new { a.PersonAId, a.PersonBId, a.Type })
            .ToListAsync(cancellationToken);

        var roles = LinkSuggestionScorer.OffenderRoles.ToArray();
        var coOffences = await (
                from mine in _db.EventPersons.AsNoTracking()
                join other in _db.EventPersons.AsNoTracking() on mine.CrimeEventId equals other.CrimeEventId
                where ids.Contains(mine.PersonId)
                    && roles.Contains(mine.Role)
                    && roles.Contains(other.Role)
                    && other.PersonId != mine.PersonId
                select new { From = mine.PersonId, To = other.PersonId, EventId = mine.CrimeEventId })
            .Distinct()
            .ToListAsync(cancellationToken);

        var wanted = ids.ToHashSet();
        var rows = new List<PersonEdgeRow>(associations.Count * 2 + coOffences.Count);
        foreach (var a in associations)
        {
            if (wanted.Contains(a.PersonAId))
            {
                rows.Add(new PersonEdgeRow(a.PersonAId, a.PersonBId, a.Type, null));
            }

            if (wanted.Contains(a.PersonBId))
            {
                rows.Add(new PersonEdgeRow(a.PersonBId, a.PersonAId, a.Type, null));
            }
        }

        rows.AddRange(coOffences.Select(c => new PersonEdgeRow(c.From, c.To, null, c.EventId)));
        return rows;
    }

    public async Task<IReadOnlySet<(Guid A, Guid B)>> DismissedPairsAsync(
        IReadOnlyCollection<Guid> personIds,
        CancellationToken cancellationToken)
    {
        var ids = personIds.Distinct().ToArray();
        var pairs = await _db.DismissedSuggestions
            .AsNoTracking()
            .Where(d => ids.Contains(d.PersonAId) || ids.Contains(d.PersonBId))
            .Select(d => new { d.PersonAId, d.PersonBId })
            .ToListAsync(cancellationToken);
        return pairs.Select(p => (p.PersonAId, p.PersonBId)).ToHashSet();
    }

    public Task<DismissedSuggestion?> GetDismissalAsync(
        Guid personId,
        Guid otherPersonId,
        CancellationToken cancellationToken)
    {
        var (a, b) = PersonAssociation.OrderPair(personId, otherPersonId);
        return _db.DismissedSuggestions.FirstOrDefaultAsync(
            d => d.PersonAId == a && d.PersonBId == b, cancellationToken);
    }

    public async Task AddDismissalAsync(DismissedSuggestion dismissal, CancellationToken cancellationToken)
    {
        await _db.DismissedSuggestions.AddAsync(dismissal, cancellationToken);
    }

    public Task RemoveDismissalAsync(DismissedSuggestion dismissal, CancellationToken cancellationToken)
    {
        _db.DismissedSuggestions.Remove(dismissal);
        return Task.CompletedTask;
    }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken)
    {
        return _db.SaveChangesWithConflictDetectionAsync(cancellationToken);
    }
}
