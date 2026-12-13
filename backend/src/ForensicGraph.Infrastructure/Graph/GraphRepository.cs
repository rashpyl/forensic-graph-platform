using ForensicGraph.Application.Common;
using ForensicGraph.Application.Graph;
using ForensicGraph.Domain.CrimeEvents;
using ForensicGraph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ForensicGraph.Infrastructure.Graph;

/// <summary>
/// <see cref="IGraphRepository"/> on PostgreSQL. The walk is one recursive CTE over the
/// <c>graph_edges</c> view, the path search one query per BFS level; node attributes and
/// edges are ordinary queries by id lists.
/// </summary>
public sealed class GraphRepository : IGraphRepository
{
    /// <summary>Time limit per query, so a walk around a huge hub fails fast instead of holding a connection.</summary>
    internal static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(5);

    private readonly ForensicGraphDbContext _db;

    public GraphRepository(ForensicGraphDbContext db)
    {
        _db = db;
    }

    public Task<bool> ExistsAsync(GraphNodeRef node, CancellationToken cancellationToken) => node.Type switch
    {
        GraphNodeTypes.Event => _db.CrimeEvents.AnyAsync(e => e.Id == node.EntityId, cancellationToken),
        GraphNodeTypes.Person => _db.Persons.AnyAsync(p => p.Id == node.EntityId, cancellationToken),
        GraphNodeTypes.Location => _db.Locations.AnyAsync(l => l.Id == node.EntityId, cancellationToken),
        _ => Task.FromResult(false),
    };

    public Task<IReadOnlyList<GraphWalkRow>> WalkAsync(
        GraphNodeRef start, int maxDepth, int take, CancellationToken cancellationToken) =>
        WithTimeoutAsync<IReadOnlyList<GraphWalkRow>>(async () =>
        {
            // UNION (not UNION ALL) drops repeated (node, depth) rows, so cycles do not
            // multiply the work; the depth bound ends the recursion.
            var rows = await _db.Database.SqlQuery<WalkRow>($"""
                WITH RECURSIVE walk(node_type, node_id, depth) AS (
                    SELECT {start.Type}::text, {start.EntityId}, 0
                  UNION
                    SELECT e.dst_type, e.dst_id, w.depth + 1
                    FROM walk w
                    JOIN graph_edges e ON e.src_type = w.node_type AND e.src_id = w.node_id
                    WHERE w.depth < {maxDepth} AND e.dst_id IS NOT NULL
                )
                SELECT node_type AS "NodeType", node_id AS "NodeId", MIN(depth) AS "Depth"
                FROM walk
                GROUP BY node_type, node_id
                ORDER BY 3, 1, 2
                LIMIT {take}
                """).ToListAsync(cancellationToken);
            return rows.Select(r => new GraphWalkRow(new GraphNodeRef(r.NodeType, r.NodeId), r.Depth)).ToList();
        });

    public Task<IReadOnlyList<GraphStepRow>> ExpandAsync(
        IReadOnlyCollection<GraphNodeRef> frontier, SkipPlacesAndOfficers? skip, CancellationToken cancellationToken) =>
        WithTimeoutAsync<IReadOnlyList<GraphStepRow>>(async () =>
        {
            var ids = frontier.Select(n => n.EntityId).Distinct().ToArray();
            var rows = skip is null
                ? await _db.Database.SqlQuery<StepRow>($"""
                    SELECT DISTINCT src_type AS "FromType", src_id AS "FromId", dst_type AS "ToType", dst_id AS "ToId"
                    FROM graph_edges
                    WHERE src_id = ANY({ids}) AND dst_id IS NOT NULL
                    ORDER BY 1, 2, 3, 4
                    """).ToListAsync(cancellationToken)
                : await ExpandSkippingAsync(ids, skip.Except.Select(n => n.EntityId).ToArray(), cancellationToken);
            var wanted = frontier.ToHashSet();
            return rows
                .Select(r => new GraphStepRow(new GraphNodeRef(r.FromType, r.FromId), new GraphNodeRef(r.ToType, r.ToId)))
                .Where(r => wanted.Contains(r.From))
                .ToList();
        });

    /// <summary>
    /// <see cref="ExpandAsync"/> without places and without persons whose every role is
    /// Officer (bool_and is NULL for a person with no events, who is kept).
    /// </summary>
    private Task<List<StepRow>> ExpandSkippingAsync(Guid[] ids, Guid[] except, CancellationToken cancellationToken) =>
        _db.Database.SqlQuery<StepRow>($"""
            SELECT DISTINCT g.src_type AS "FromType", g.src_id AS "FromId", g.dst_type AS "ToType", g.dst_id AS "ToId"
            FROM graph_edges g
            WHERE g.src_id = ANY({ids}) AND g.dst_id IS NOT NULL
              AND (g.dst_id = ANY({except})
                   OR (g.dst_type <> 'location'
                       AND NOT (g.dst_type = 'person'
                                AND (SELECT bool_and(ep.role = {(int)EventRole.Officer})
                                     FROM event_persons ep WHERE ep.person_id = g.dst_id) IS TRUE)))
            ORDER BY 1, 2, 3, 4
            """).ToListAsync(cancellationToken);

    public Task<GraphNodeData> GetNodesAsync(
        IReadOnlyCollection<GraphNodeRef> nodes, CancellationToken cancellationToken) =>
        WithTimeoutAsync(async () =>
        {
            var eventIds = IdsOf(nodes, GraphNodeTypes.Event);
            var personIds = IdsOf(nodes, GraphNodeTypes.Person);
            var locationIds = IdsOf(nodes, GraphNodeTypes.Location);

            var events = await _db.CrimeEvents
                .Where(e => eventIds.Contains(e.Id))
                .Select(e => new GraphEventRow(e.Id, e.Title, e.EventType, e.Severity, e.OccurredAt, e.LocationId))
                .ToListAsync(cancellationToken);
            var persons = await _db.Persons
                .Where(p => personIds.Contains(p.Id))
                .Select(p => new GraphPersonRow(p.Id, p.FirstName, p.LastName))
                .ToListAsync(cancellationToken);
            var locations = await _db.Locations
                .Where(l => locationIds.Contains(l.Id))
                .Select(l => new GraphLocationRow(l.Id, l.Latitude, l.Longitude, l.Address,
                    _db.CrimeEvents.Count(e => e.LocationId == l.Id)))
                .ToListAsync(cancellationToken);
            return new GraphNodeData(events, persons, locations);
        });

    public Task<GraphEdgeData> GetEdgesAsync(
        IReadOnlyCollection<GraphNodeRef> nodes, CancellationToken cancellationToken) =>
        WithTimeoutAsync(async () =>
        {
            var eventIds = IdsOf(nodes, GraphNodeTypes.Event);
            var personIds = IdsOf(nodes, GraphNodeTypes.Person);

            var involvements = await _db.EventPersons.AsNoTracking()
                .Where(ep => eventIds.Contains(ep.CrimeEventId) && personIds.Contains(ep.PersonId))
                .ToListAsync(cancellationToken);
            var links = await _db.EventLinks.AsNoTracking()
                .Where(l => eventIds.Contains(l.FromEventId) && eventIds.Contains(l.ToEventId))
                .ToListAsync(cancellationToken);
            var associations = await _db.PersonAssociations.AsNoTracking()
                .Where(a => personIds.Contains(a.PersonAId) && personIds.Contains(a.PersonBId))
                .ToListAsync(cancellationToken);
            return new GraphEdgeData(involvements, links, associations);
        });

    public Task<IReadOnlyDictionary<GraphNodeRef, int>> CountNeighboursAsync(
        IReadOnlyCollection<GraphNodeRef> nodes, CancellationToken cancellationToken) =>
        WithTimeoutAsync<IReadOnlyDictionary<GraphNodeRef, int>>(async () =>
        {
            var ids = nodes.Select(n => n.EntityId).Distinct().ToArray();
            var rows = await _db.Database.SqlQuery<DegreeRow>($"""
                SELECT src_type AS "NodeType", src_id AS "NodeId", COUNT(DISTINCT dst_id)::int AS "Degree"
                FROM graph_edges
                WHERE src_id = ANY({ids}) AND dst_id IS NOT NULL
                GROUP BY src_type, src_id
                """).ToListAsync(cancellationToken);
            var wanted = nodes.ToHashSet();
            return rows
                .Select(r => (Node: new GraphNodeRef(r.NodeType, r.NodeId), r.Degree))
                .Where(r => wanted.Contains(r.Node))
                .ToDictionary(r => r.Node, r => r.Degree);
        });

    private static Guid[] IdsOf(IEnumerable<GraphNodeRef> nodes, string type) =>
        nodes.Where(n => n.Type == type).Select(n => n.EntityId).ToArray();

    /// <summary>Runs <paramref name="query"/> with <see cref="CommandTimeout"/> and reports a timeout as <see cref="QueryTimeoutException"/>.</summary>
    private async Task<T> WithTimeoutAsync<T>(Func<Task<T>> query)
    {
        var previous = _db.Database.GetCommandTimeout();
        _db.Database.SetCommandTimeout(CommandTimeout);
        try
        {
            return await query();
        }
        catch (NpgsqlException ex) when (ex.InnerException is TimeoutException)
        {
            throw new QueryTimeoutException("The graph query exceeded its time limit.", ex);
        }
        finally
        {
            _db.Database.SetCommandTimeout(previous);
        }
    }

    private sealed class WalkRow
    {
        public string NodeType { get; init; } = string.Empty;
        public Guid NodeId { get; init; }
        public int Depth { get; init; }
    }

    private sealed class StepRow
    {
        public string FromType { get; init; } = string.Empty;
        public Guid FromId { get; init; }
        public string ToType { get; init; } = string.Empty;
        public Guid ToId { get; init; }
    }

    private sealed class DegreeRow
    {
        public string NodeType { get; init; } = string.Empty;
        public Guid NodeId { get; init; }
        public int Degree { get; init; }
    }
}
