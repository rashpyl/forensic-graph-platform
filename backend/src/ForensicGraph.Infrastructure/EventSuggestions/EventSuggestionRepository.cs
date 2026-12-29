using ForensicGraph.Application.EventSuggestions;
using ForensicGraph.Domain.CrimeEvents;
using ForensicGraph.Domain.Persons;
using ForensicGraph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ForensicGraph.Infrastructure.EventSuggestions;

/// <summary>EF Core-backed <see cref="IEventSuggestionRepository"/>.</summary>
public sealed class EventSuggestionRepository : IEventSuggestionRepository
{
    private readonly ForensicGraphDbContext _db;

    public EventSuggestionRepository(ForensicGraphDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<EventSuggestionRow>> ForEventAsync(
        Guid eventId, double minProbability, int limit, CancellationToken cancellationToken)
    {
        var linked = _db.EventLinks
            .Where(l => l.FromEventId == eventId || l.ToEventId == eventId)
            .Select(l => l.FromEventId == eventId ? l.ToEventId : l.FromEventId);
        var dismissed = _db.DismissedEventSuggestions
            .Where(d => d.EventAId == eventId || d.EventBId == eventId)
            .Select(d => d.EventAId == eventId ? d.EventBId : d.EventAId);

        var query =
            from s in _db.EventLinkSuggestions.AsNoTracking()
            where (s.EventAId == eventId || s.EventBId == eventId) && s.Probability >= minProbability
            let other = s.EventAId == eventId ? s.EventBId : s.EventAId
            where !linked.Contains(other) && !dismissed.Contains(other)
            join e in _db.CrimeEvents.AsNoTracking() on other equals e.Id
            orderby s.Probability descending, other
            select new EventSuggestionRow(other, e.Title, e.EventType, e.OccurredAt, e.Address, s.Probability, s.Explanation);
        return await query.Take(limit).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<EventLinkSuggestion>> BetweenAsync(
        IReadOnlyCollection<Guid> eventIds, double minProbability, int limit, CancellationToken cancellationToken)
    {
        var ids = eventIds.ToArray();
        var rows = await _db.EventLinkSuggestions.AsNoTracking()
            .Where(s => ids.Contains(s.EventAId) && ids.Contains(s.EventBId) && s.Probability >= minProbability)
            .ToListAsync(cancellationToken);
        if (rows.Count == 0)
        {
            return rows;
        }

        var linked = (await _db.EventLinks.AsNoTracking()
                .Where(l => ids.Contains(l.FromEventId) && ids.Contains(l.ToEventId))
                .Select(l => new { l.FromEventId, l.ToEventId })
                .ToListAsync(cancellationToken))
            .Select(l => PersonAssociation.OrderPair(l.FromEventId, l.ToEventId))
            .ToHashSet();
        var dismissed = (await _db.DismissedEventSuggestions.AsNoTracking()
                .Where(d => ids.Contains(d.EventAId) && ids.Contains(d.EventBId))
                .Select(d => new { d.EventAId, d.EventBId })
                .ToListAsync(cancellationToken))
            .Select(d => (d.EventAId, d.EventBId))
            .ToHashSet();

        return rows
            .Where(r => !linked.Contains((r.EventAId, r.EventBId)) && !dismissed.Contains((r.EventAId, r.EventBId)))
            .OrderByDescending(r => r.Probability)
            .ThenBy(r => r.EventAId)
            .ThenBy(r => r.EventBId)
            .Take(limit)
            .ToList();
    }

    public Task<EventLinkModelRun?> LatestRunAsync(CancellationToken cancellationToken) =>
        _db.EventLinkModelRuns.AsNoTracking().OrderByDescending(r => r.ComputedAt).ThenByDescending(r => r.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<bool> LinkedAsync(Guid eventId, Guid otherEventId, CancellationToken cancellationToken) =>
        _db.EventLinks.AnyAsync(
            l => (l.FromEventId == eventId && l.ToEventId == otherEventId)
                || (l.FromEventId == otherEventId && l.ToEventId == eventId),
            cancellationToken);

    public Task<DismissedEventSuggestion?> GetDismissalAsync(Guid eventId, Guid otherEventId, CancellationToken cancellationToken)
    {
        var (a, b) = PersonAssociation.OrderPair(eventId, otherEventId);
        return _db.DismissedEventSuggestions.FirstOrDefaultAsync(d => d.EventAId == a && d.EventBId == b, cancellationToken);
    }

    public async Task AddDismissalAsync(DismissedEventSuggestion dismissal, CancellationToken cancellationToken) =>
        await _db.DismissedEventSuggestions.AddAsync(dismissal, cancellationToken);

    public Task RemoveDismissalAsync(DismissedEventSuggestion dismissal, CancellationToken cancellationToken)
    {
        _db.DismissedEventSuggestions.Remove(dismissal);
        return Task.CompletedTask;
    }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken) =>
        _db.SaveChangesWithConflictDetectionAsync(cancellationToken);
}
