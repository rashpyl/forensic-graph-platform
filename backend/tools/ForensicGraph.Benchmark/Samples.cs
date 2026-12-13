using ForensicGraph.Application.Graph;

namespace ForensicGraph.Benchmark;

/// <summary>Implementations of the neighbourhood walk that are compared.</summary>
public static class WalkImplementations
{
    /// <summary>The application's walk: one recursive CTE.</summary>
    public const string Cte = "cte";

    /// <summary><see cref="LevelWalkRepository"/>: one query per level.</summary>
    public const string Levels = "levels";
}

/// <summary>Sets of start nodes for the neighbourhood.</summary>
public static class StartSets
{
    /// <summary>Random nodes of each type: the typical request.</summary>
    public const string Random = "random";

    /// <summary>The nodes with the most neighbours of each type: the worst case.</summary>
    public const string Hubs = "hubs";
}

/// <summary>
/// One neighbourhood request. <see cref="TotalMs"/> is the whole service call (walk, node
/// data, edges, neighbour counts), <see cref="WalkMs"/> the walk alone. <see cref="SameWalk"/>
/// tells for <see cref="WalkImplementations.Levels"/> whether the walk matched the CTE.
/// </summary>
public sealed record NeighborhoodSample(
    string Set,
    string Implementation,
    GraphNodeRef Start,
    int Depth,
    double TotalMs,
    double WalkMs,
    int Nodes,
    int Edges,
    bool Truncated,
    bool TimedOut,
    bool? SameWalk = null);

/// <summary>Kinds of node pairs for the path search.</summary>
public static class PathPairKinds
{
    /// <summary>Two random nodes: mostly no path within the depth, the search runs to the end.</summary>
    public const string Random = "random";

    /// <summary>The target is a random node 2 to 4 edges from the start, so a path exists.</summary>
    public const string Connected = "connected";
}

/// <summary>One path request; <see cref="Length"/> is in edges, 0 when no path was found.</summary>
public sealed record PathSample(
    string Kind,
    GraphNodeRef From,
    GraphNodeRef To,
    double TotalMs,
    bool Found,
    int Length,
    bool TimedOut);

/// <summary>The plan of one typical walk: the start node with the median walk time at that depth.</summary>
public sealed record ExplainedWalk(int Depth, GraphNodeRef Start, string Plan);

/// <summary>Everything measured on one dataset.</summary>
public sealed record DatasetResult(
    BenchmarkDataset Dataset,
    DatasetInfo Info,
    IReadOnlyList<NeighborhoodSample> Neighborhoods,
    IReadOnlyList<PathSample> Paths,
    IReadOnlyList<ExplainedWalk> Plans);
