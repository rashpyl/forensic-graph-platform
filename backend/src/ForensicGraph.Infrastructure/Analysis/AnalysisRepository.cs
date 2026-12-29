using ForensicGraph.Application.Analysis;
using ForensicGraph.Domain.CrimeEvents;
using ForensicGraph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ForensicGraph.Infrastructure.Analysis;

/// <summary>EF Core-backed <see cref="IAnalysisRepository"/>. Aggregates run in PostgreSQL; the network is loaded as id pairs.</summary>
public sealed class AnalysisRepository : IAnalysisRepository
{
    private readonly ForensicGraphDbContext _db;

    public AnalysisRepository(ForensicGraphDbContext db)
    {
        _db = db;
    }

    private IQueryable<CrimeEvent> Events(DateTime? from, DateTime? to)
    {
        var events = _db.CrimeEvents.AsNoTracking();
        if (from is not null)
        {
            events = events.Where(e => e.OccurredAt >= from);
        }

        if (to is not null)
        {
            events = events.Where(e => e.OccurredAt < to);
        }

        return events;
    }

    public async Task<StatisticsTotalsDto> TotalsAsync(DateTime? from, DateTime? to, CancellationToken cancellationToken) =>
        new(
            await Events(from, to).CountAsync(cancellationToken),
            await _db.Persons.CountAsync(cancellationToken),
            await _db.Locations.CountAsync(cancellationToken),
            await _db.EventLinks.CountAsync(cancellationToken),
            await _db.PersonAssociations.CountAsync(cancellationToken));

    public async Task<IReadOnlyList<TypeCountDto>> ByTypeAsync(DateTime? from, DateTime? to, CancellationToken cancellationToken)
    {
        var rows = await Events(from, to)
            .GroupBy(e => e.EventType)
            .Select(g => new { Type = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        return rows.OrderByDescending(r => r.Count).ThenBy(r => r.Type).Select(r => new TypeCountDto(r.Type, r.Count)).ToList();
    }

    public async Task<IReadOnlyList<SeverityCountDto>> BySeverityAsync(DateTime? from, DateTime? to, CancellationToken cancellationToken)
    {
        var rows = await Events(from, to)
            .GroupBy(e => e.Severity)
            .Select(g => new { Severity = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        return rows.OrderBy(r => r.Severity).Select(r => new SeverityCountDto(r.Severity, r.Count)).ToList();
    }

    public async Task<IReadOnlyList<(int Year, int Month, int Count)>> MonthlyAsync(
        DateTime? from, DateTime? to, CancellationToken cancellationToken)
    {
        var rows = await Events(from, to)
            .GroupBy(e => new { e.OccurredAt.Year, e.OccurredAt.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, Count = g.Count() })
            .ToListAsync(cancellationToken);
        return rows.Select(r => (r.Year, r.Month, r.Count)).ToList();
    }

    public async Task<IReadOnlyList<HotspotDto>> HotspotsAsync(
        DateTime? from, DateTime? to, int limit, CancellationToken cancellationToken)
    {
        var events = Events(from, to).Where(e => e.LocationId != null);
        var top = await events
            .GroupBy(e => e.LocationId!.Value)
            .Select(g => new { LocationId = g.Key, Count = g.Count() })
            .OrderByDescending(g => g.Count).ThenBy(g => g.LocationId)
            .Take(limit)
            .ToListAsync(cancellationToken);
        if (top.Count == 0)
        {
            return [];
        }

        var ids = top.Select(t => t.LocationId).ToList();
        var places = await _db.Locations.AsNoTracking()
            .Where(l => ids.Contains(l.Id))
            .ToDictionaryAsync(l => l.Id, cancellationToken);
        var types = await events
            .Where(e => ids.Contains(e.LocationId!.Value))
            .GroupBy(e => new { LocationId = e.LocationId!.Value, e.EventType })
            .Select(g => new { g.Key.LocationId, g.Key.EventType, Count = g.Count() })
            .ToListAsync(cancellationToken);
        var topType = types
            .GroupBy(t => t.LocationId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(t => t.Count).ThenBy(t => t.EventType).First().EventType);

        return top
            .Select(t => new HotspotDto(
                t.LocationId, places[t.LocationId].Address, places[t.LocationId].Latitude, places[t.LocationId].Longitude,
                t.Count, topType[t.LocationId]))
            .ToList();
    }

    public async Task<NetworkData> NetworkAsync(CancellationToken cancellationToken)
    {
        var events = await _db.CrimeEvents.AsNoTracking().Select(e => e.Id).ToListAsync(cancellationToken);
        // A person counts unless every role they have is Officer (a person with no events is kept).
        var persons = await _db.Persons.AsNoTracking()
            .Where(p => !_db.EventPersons.Any(ep => ep.PersonId == p.Id)
                        || _db.EventPersons.Any(ep => ep.PersonId == p.Id && ep.Role != EventRole.Officer))
            .Select(p => p.Id)
            .ToListAsync(cancellationToken);
        var participations = await _db.EventPersons.AsNoTracking()
            .Where(ep => ep.Role != EventRole.Officer)
            .Select(ep => new { ep.CrimeEventId, ep.PersonId })
            .Distinct()
            .ToListAsync(cancellationToken);
        var links = await _db.EventLinks.AsNoTracking()
            .Select(l => new { l.FromEventId, l.ToEventId })
            .ToListAsync(cancellationToken);
        // Several associations of different types between one pair are one edge.
        var associations = await _db.PersonAssociations.AsNoTracking()
            .Select(a => new { a.PersonAId, a.PersonBId })
            .Distinct()
            .ToListAsync(cancellationToken);

        return new NetworkData(
            events,
            persons,
            participations.Select(p => (p.CrimeEventId, p.PersonId)).ToList(),
            links.Select(l => (l.FromEventId, l.ToEventId)).ToList(),
            associations.Select(a => (a.PersonAId, a.PersonBId)).ToList());
    }

    public async Task<IReadOnlyDictionary<Guid, string>> PersonNamesAsync(
        IReadOnlyCollection<Guid> personIds, CancellationToken cancellationToken)
    {
        var ids = personIds.ToArray();
        return await _db.Persons.AsNoTracking()
            .Where(p => ids.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => (p.FirstName + " " + p.LastName).Trim(), cancellationToken);
    }

    public async Task<IReadOnlyList<(Guid From, Guid To)>> LinksTouchingAsync(
        IReadOnlyCollection<Guid> eventIds, CancellationToken cancellationToken)
    {
        var ids = eventIds.ToArray();
        var rows = await _db.EventLinks.AsNoTracking()
            .Where(l => ids.Contains(l.FromEventId) || ids.Contains(l.ToEventId))
            .Select(l => new { l.FromEventId, l.ToEventId })
            .ToListAsync(cancellationToken);
        return rows.Select(r => (r.FromEventId, r.ToEventId)).ToList();
    }

    public async Task<IReadOnlyList<CaseEventDto>> CaseEventsAsync(
        IReadOnlyCollection<Guid> eventIds, CancellationToken cancellationToken)
    {
        var ids = eventIds.ToArray();
        var rows = await (
                from e in _db.CrimeEvents.AsNoTracking()
                where ids.Contains(e.Id)
                join l in _db.Locations.AsNoTracking() on e.LocationId equals l.Id into place
                from l in place.DefaultIfEmpty()
                select new { Event = e, Place = l })
            .ToListAsync(cancellationToken);
        return rows
            .Select(r => new CaseEventDto(
                r.Event.Id, r.Event.Title, r.Event.EventType, r.Event.OccurredAt, r.Event.Severity, r.Event.LocationId,
                r.Place?.Address ?? r.Event.Address,
                r.Place?.Latitude ?? r.Event.Latitude,
                r.Place?.Longitude ?? r.Event.Longitude))
            .ToList();
    }

    public Task<bool> EventExistsAsync(Guid eventId, CancellationToken cancellationToken) =>
        _db.CrimeEvents.AnyAsync(e => e.Id == eventId, cancellationToken);
}
