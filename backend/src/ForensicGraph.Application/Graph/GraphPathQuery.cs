namespace ForensicGraph.Application.Graph;

/// <summary>Query parameters of <c>GET /api/graph/path</c>.</summary>
public sealed record GraphPathQuery
{
    public const int LowestMaxDepth = 1;
    public const int HighestMaxDepth = 6;

    /// <summary>Start node, <c>"{type}:{guid}"</c>.</summary>
    public string? From { get; init; }

    /// <summary>End node, <c>"{type}:{guid}"</c>.</summary>
    public string? To { get; init; }

    /// <summary>Longest path to look for, in edges.</summary>
    public int MaxDepth { get; init; } = 4;

    /// <summary>
    /// The path must not pass through places or through persons who appear in events only
    /// as officers: both link many unrelated cases. The two ends are allowed anyway.
    /// </summary>
    public bool IgnorePlacesAndOfficers { get; init; }
}
