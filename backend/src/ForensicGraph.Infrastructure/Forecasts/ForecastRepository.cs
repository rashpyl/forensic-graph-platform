using ForensicGraph.Application.Forecasts;
using ForensicGraph.Domain.CrimeEvents;
using ForensicGraph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ForensicGraph.Infrastructure.Forecasts;

/// <summary>EF Core-backed <see cref="IForecastRepository"/>; only reads.</summary>
public sealed class ForecastRepository : IForecastRepository
{
    private readonly ForensicGraphDbContext _db;

    public ForecastRepository(ForensicGraphDbContext db)
    {
        _db = db;
    }

    public Task<ForecastRun?> LatestRunAsync(CancellationToken cancellationToken) =>
        _db.ForecastRuns.AsNoTracking().OrderByDescending(r => r.Id).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<CaseForecast>> ForEventsAsync(
        IReadOnlyCollection<Guid> eventIds, double minProbability30, int limit, CancellationToken cancellationToken)
    {
        var ids = eventIds.ToArray();
        return await _db.CaseForecasts.AsNoTracking()
            .Where(f => f.Probability30 >= minProbability30 && f.EventIds.Any(e => ids.Contains(e)))
            .OrderByDescending(f => f.Probability30).ThenBy(f => f.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> CaseEventIdsAsync(Guid eventId, DateTime? until, CancellationToken cancellationToken)
    {
        var last = until ?? DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc);
        // UNION (not UNION ALL) drops events already found, so cycles of links end.
        return await _db.Database.SqlQuery<Guid>($"""
            WITH RECURSIVE joined(id) AS (
                SELECT {eventId}::uuid
                UNION
                SELECT e.id
                FROM joined j
                JOIN event_links l ON j.id IN (l.from_event_id, l.to_event_id)
                JOIN crime_events e ON e.id = CASE WHEN l.from_event_id = j.id THEN l.to_event_id ELSE l.from_event_id END
                WHERE e.occurred_at <= {last}
            )
            SELECT id AS "Value" FROM joined
            """).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ForecastEventRow>> EventsAsync(
        IReadOnlyCollection<Guid> eventIds, CancellationToken cancellationToken)
    {
        var ids = eventIds.ToArray();
        return await _db.CrimeEvents.AsNoTracking()
            .Where(e => ids.Contains(e.Id))
            .Select(e => new ForecastEventRow(
                e.Id, e.Title, e.EventType, e.OccurredAt, e.LocationId, e.Address, e.Latitude, e.Longitude))
            .ToListAsync(cancellationToken);
    }
}
