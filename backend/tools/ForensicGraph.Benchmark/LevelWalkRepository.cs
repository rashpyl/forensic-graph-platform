using ForensicGraph.Application.Graph;

namespace ForensicGraph.Benchmark;

/// <summary>
/// The other neighbourhood walk of the comparison: breadth-first search in C#, one
/// <see cref="IGraphRepository.ExpandAsync"/> query per level instead of one recursive CTE.
/// It knows every visited node, so it never follows an edge back, and stops as soon as
/// <c>take</c> nodes are found. Every other call goes to the wrapped repository.
/// </summary>
public sealed class LevelWalkRepository : IGraphRepository
{
    private readonly IGraphRepository _inner;

    public LevelWalkRepository(IGraphRepository inner)
    {
        _inner = inner;
    }

    /// <summary>
    /// Same rows in the same order as the CTE (depth, then type, then id as PostgreSQL sorts
    /// uuids), so both walks cut a large neighbourhood at the same node.
    /// </summary>
    public async Task<IReadOnlyList<GraphWalkRow>> WalkAsync(
        GraphNodeRef start, int maxDepth, int take, CancellationToken cancellationToken)
    {
        var visited = new HashSet<GraphNodeRef> { start };
        var walk = new List<GraphWalkRow> { new(start, 0) };
        List<GraphNodeRef> frontier = [start];

        for (var depth = 1; depth <= maxDepth && frontier.Count > 0 && walk.Count < take; depth++)
        {
            var steps = await _inner.ExpandAsync(frontier, null, cancellationToken);
            frontier = steps.Select(s => s.To).Where(visited.Add).ToList();
            frontier.Sort(CompareAsPostgres);
            walk.AddRange(frontier.Select(node => new GraphWalkRow(node, depth)));
        }

        return walk.Take(take).ToList();
    }

    public Task<bool> ExistsAsync(GraphNodeRef node, CancellationToken cancellationToken) =>
        _inner.ExistsAsync(node, cancellationToken);

    public Task<IReadOnlyList<GraphStepRow>> ExpandAsync(
        IReadOnlyCollection<GraphNodeRef> frontier, SkipPlacesAndOfficers? skip, CancellationToken cancellationToken) =>
        _inner.ExpandAsync(frontier, skip, cancellationToken);

    public Task<GraphNodeData> GetNodesAsync(
        IReadOnlyCollection<GraphNodeRef> nodes, CancellationToken cancellationToken) =>
        _inner.GetNodesAsync(nodes, cancellationToken);

    public Task<GraphEdgeData> GetEdgesAsync(
        IReadOnlyCollection<GraphNodeRef> nodes, CancellationToken cancellationToken) =>
        _inner.GetEdgesAsync(nodes, cancellationToken);

    public Task<IReadOnlyDictionary<GraphNodeRef, int>> CountNeighboursAsync(
        IReadOnlyCollection<GraphNodeRef> nodes, CancellationToken cancellationToken) =>
        _inner.CountNeighboursAsync(nodes, cancellationToken);

    /// <summary>
    /// The CTE's <c>ORDER BY node_type, node_id</c>. PostgreSQL compares uuids byte by byte in
    /// their written order, and so does <see cref="Guid.CompareTo(Guid)"/>.
    /// </summary>
    private static int CompareAsPostgres(GraphNodeRef a, GraphNodeRef b)
    {
        var byType = string.CompareOrdinal(a.Type, b.Type);
        return byType != 0 ? byType : a.EntityId.CompareTo(b.EntityId);
    }
}
