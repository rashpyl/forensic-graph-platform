using System.Diagnostics;
using ForensicGraph.Application.Graph;

namespace ForensicGraph.Benchmark;

/// <summary>
/// Passes every call to the wrapped repository and remembers the last walk and how long it
/// took, so the walk can be timed apart from the rest of a neighbourhood request.
/// </summary>
public sealed class TimedRepository : IGraphRepository
{
    private readonly IGraphRepository _inner;

    public TimedRepository(IGraphRepository inner)
    {
        _inner = inner;
    }

    public IReadOnlyList<GraphWalkRow> LastWalk { get; private set; } = [];

    public TimeSpan LastWalkTime { get; private set; }

    public async Task<IReadOnlyList<GraphWalkRow>> WalkAsync(
        GraphNodeRef start, int maxDepth, int take, CancellationToken cancellationToken)
    {
        LastWalk = [];
        LastWalkTime = TimeSpan.Zero;
        var started = Stopwatch.GetTimestamp();
        var walk = await _inner.WalkAsync(start, maxDepth, take, cancellationToken);
        LastWalkTime = Stopwatch.GetElapsedTime(started);
        LastWalk = walk;
        return walk;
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
}
