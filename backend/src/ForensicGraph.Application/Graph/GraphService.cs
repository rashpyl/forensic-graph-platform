using System.Globalization;
using ForensicGraph.Application.Common;

namespace ForensicGraph.Application.Graph;

/// <summary>
/// Graph use cases. The repository finds the nodes; this service builds the response:
/// collapses roles and link directions into single edges, drops edges that leave the
/// graph and counts hidden neighbours.
/// </summary>
public sealed class GraphService
{
    public const string NeighborhoodTooLarge = "The graph around this node is too large, reduce the depth.";

    private readonly IGraphRepository _repository;

    public GraphService(IGraphRepository repository)
    {
        _repository = repository;
    }

    /// <summary>
    /// Nodes within <see cref="GraphNeighborhoodQuery.Depth"/> edges of the start node and the
    /// edges between them. Above <see cref="GraphNeighborhoodQuery.Limit"/> the nearest
    /// nodes are kept and the result is flagged as truncated.
    /// </summary>
    public async Task<GraphDto> GetNeighborhoodAsync(GraphNeighborhoodQuery query, CancellationToken cancellationToken)
    {
        var start = GraphNodeRef.Parse(query.Node);
        var errors = new List<string>();
        if (query.Depth is < GraphNeighborhoodQuery.MinDepth or > GraphNeighborhoodQuery.MaxDepth)
        {
            errors.Add($"Depth must be between {GraphNeighborhoodQuery.MinDepth} and {GraphNeighborhoodQuery.MaxDepth}.");
        }

        if (query.Limit is < GraphNeighborhoodQuery.MinLimit or > GraphNeighborhoodQuery.MaxLimit)
        {
            errors.Add($"Limit must be between {GraphNeighborhoodQuery.MinLimit} and {GraphNeighborhoodQuery.MaxLimit}.");
        }

        if (errors.Count > 0)
        {
            throw new ValidationFailedException(errors);
        }

        if (!await _repository.ExistsAsync(start, cancellationToken))
        {
            throw new NotFoundException("Graph node", start);
        }

        try
        {
            // One extra row tells whether the limit cut anything off.
            var walk = await _repository.WalkAsync(start, query.Depth, query.Limit + 1, cancellationToken);
            return await BuildAsync(walk.Take(query.Limit).ToList(), walk.Count > query.Limit, cancellationToken);
        }
        catch (QueryTimeoutException ex)
        {
            throw new QueryTimeoutException(NeighborhoodTooLarge, ex);
        }
    }

    private async Task<GraphDto> BuildAsync(
        IReadOnlyList<GraphWalkRow> walk, bool truncated, CancellationToken cancellationToken)
    {
        var refs = walk.Select(w => w.Node).ToList();
        var data = await _repository.GetNodesAsync(refs, cancellationToken);
        var raw = await _repository.GetEdgesAsync(refs, cancellationToken);
        var degrees = await _repository.CountNeighboursAsync(refs, cancellationToken);

        var nodes = new List<GraphNodeDto>();
        var events = data.Events.ToDictionary(e => e.Id);
        var persons = data.Persons.ToDictionary(p => p.Id);
        var locations = data.Locations.ToDictionary(l => l.Id);
        foreach (var (node, depth) in walk)
        {
            // A row deleted between the walk and this read is skipped.
            var dto = node.Type switch
            {
                GraphNodeTypes.Event when events.TryGetValue(node.EntityId, out var e) => new GraphNodeDto
                {
                    Label = e.Title, EventType = e.EventType, Severity = e.Severity, OccurredAt = e.OccurredAt,
                },
                GraphNodeTypes.Person when persons.TryGetValue(node.EntityId, out var p) => new GraphNodeDto
                {
                    Label = $"{p.FirstName} {p.LastName}",
                },
                GraphNodeTypes.Location when locations.TryGetValue(node.EntityId, out var l) => new GraphNodeDto
                {
                    Label = l.Address ?? string.Create(
                        CultureInfo.InvariantCulture, $"{l.Latitude:F5}, {l.Longitude:F5}"),
                    Address = l.Address,
                    EventCount = l.EventCount,
                },
                _ => null,
            };
            if (dto is not null)
            {
                nodes.Add(dto with { Id = node.ToString(), Type = node.Type, EntityId = node.EntityId, Depth = depth });
            }
        }

        var nodeIds = nodes.Select(n => n.Id).ToHashSet();
        var edges = CollapseEdges(data, raw)
            .Where(e => nodeIds.Contains(e.Source) && nodeIds.Contains(e.Target))
            .ToList();

        var visible = edges.SelectMany(e => new[] { e.Source, e.Target })
            .GroupBy(id => id)
            .ToDictionary(g => g.Key, g => g.Count());
        nodes = nodes
            .Select(n => n with
            {
                HiddenNeighbours = Math.Max(0,
                    degrees.GetValueOrDefault(new GraphNodeRef(n.Type, n.EntityId)) - visible.GetValueOrDefault(n.Id)),
            })
            .ToList();

        return new GraphDto { Nodes = nodes, Edges = edges, Truncated = truncated };
    }

    /// <summary>
    /// Turns stored rows into one edge per pair of nodes: the roles of a person in an event
    /// become a list, and links A→B and B→A become one <c>linkedTo</c> edge.
    /// </summary>
    private static IEnumerable<GraphEdgeDto> CollapseEdges(GraphNodeData data, GraphEdgeData raw)
    {
        foreach (var g in raw.Involvements.GroupBy(ep => (ep.PersonId, ep.CrimeEventId)))
        {
            yield return Edge(GraphEdgeTypes.InvolvedIn,
                    GraphNodeRef.Person(g.Key.PersonId), GraphNodeRef.Event(g.Key.CrimeEventId))
                with { Roles = g.Select(ep => ep.Role).Distinct().Order().ToList() };
        }

        foreach (var g in raw.Links.GroupBy(l => Ordered(GraphNodeRef.Event(l.FromEventId), GraphNodeRef.Event(l.ToEventId))))
        {
            var notes = g.Select(l => l.Note).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct().ToList();
            yield return Edge(GraphEdgeTypes.LinkedTo, g.Key.A, g.Key.B)
                with { Note = notes.Count == 0 ? null : string.Join("; ", notes) };
        }

        foreach (var e in data.Events.Where(e => e.LocationId is not null))
        {
            yield return Edge(GraphEdgeTypes.LocatedAt,
                GraphNodeRef.Event(e.Id), GraphNodeRef.Location(e.LocationId!.Value));
        }

        foreach (var a in raw.Associations)
        {
            var (first, second) = Ordered(GraphNodeRef.Person(a.PersonAId), GraphNodeRef.Person(a.PersonBId));
            yield return Edge(GraphEdgeTypes.AssociatedWith, first, second)
                with { AssociationType = a.Type, Confidence = a.Confidence, Note = a.Note };
        }
    }

    private static GraphEdgeDto Edge(string type, GraphNodeRef source, GraphNodeRef target) => new()
    {
        Id = $"{type}:{source}|{target}",
        Source = source.ToString(),
        Target = target.ToString(),
        Type = type,
    };

    /// <summary>Fixed order for edges between nodes of the same type, so the edge id is stable.</summary>
    private static (GraphNodeRef A, GraphNodeRef B) Ordered(GraphNodeRef x, GraphNodeRef y) =>
        string.CompareOrdinal(x.ToString(), y.ToString()) <= 0 ? (x, y) : (y, x);
}
