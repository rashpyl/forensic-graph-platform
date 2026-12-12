namespace ForensicGraph.Application.Graph;

/// <summary>Query parameters of <c>GET /api/graph/neighborhood</c>.</summary>
public sealed record GraphNeighborhoodQuery
{
    public const int MinDepth = 1;
    public const int MaxDepth = 3;
    public const int MinLimit = 10;
    public const int MaxLimit = 300;

    /// <summary>Start node, <c>"{type}:{guid}"</c>.</summary>
    public string? Node { get; init; }

    public int Depth { get; init; } = 1;

    /// <summary>Maximum number of nodes, the start node included.</summary>
    public int Limit { get; init; } = 150;
}
