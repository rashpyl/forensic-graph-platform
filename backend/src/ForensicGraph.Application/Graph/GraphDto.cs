using ForensicGraph.Domain.CrimeEvents;
using ForensicGraph.Domain.Persons;

namespace ForensicGraph.Application.Graph;

/// <summary>A part of the graph: nodes and the edges between them.</summary>
public sealed record GraphDto
{
    public IReadOnlyList<GraphNodeDto> Nodes { get; init; } = [];
    public IReadOnlyList<GraphEdgeDto> Edges { get; init; } = [];

    /// <summary>True when the node limit cut off part of the graph; the nearest nodes are kept.</summary>
    public bool Truncated { get; init; }
}

/// <summary>
/// One node. Event fields are set only for events, <see cref="Address"/> and
/// <see cref="EventCount"/> only for locations.
/// </summary>
public sealed record GraphNodeDto
{
    /// <summary><c>"{type}:{guid}"</c>, see <see cref="GraphNodeRef"/>.</summary>
    public string Id { get; init; } = string.Empty;
    public string Type { get; init; } = string.Empty;
    public Guid EntityId { get; init; }
    public string Label { get; init; } = string.Empty;

    /// <summary>Number of edges from the start node.</summary>
    public int Depth { get; init; }

    public EventType? EventType { get; init; }
    public int? Severity { get; init; }
    public DateTime? OccurredAt { get; init; }

    public string? Address { get; init; }

    /// <summary>All events at the location, including those not in the graph.</summary>
    public int? EventCount { get; init; }

    /// <summary>Neighbours of this node left out of the graph by the depth or the limit.</summary>
    public int HiddenNeighbours { get; init; }
}

/// <summary>
/// One undirected edge. <see cref="Id"/> is <c>"{type}:{source}|{target}"</c> and does not
/// depend on how the edge was reached, so the client can merge graphs without duplicates.
/// </summary>
public sealed record GraphEdgeDto
{
    public string Id { get; init; } = string.Empty;
    public string Source { get; init; } = string.Empty;
    public string Target { get; init; } = string.Empty;
    public string Type { get; init; } = string.Empty;

    /// <summary><c>involvedIn</c>: every role of the person in the event.</summary>
    public IReadOnlyList<EventRole>? Roles { get; init; }

    /// <summary><c>linkedTo</c> and <c>associatedWith</c>.</summary>
    public string? Note { get; init; }

    public AssociationType? AssociationType { get; init; }
    public int? Confidence { get; init; }
}

/// <summary>
/// The shortest path between two nodes: its nodes in order from the start (<see cref="GraphNodeDto.Depth"/>
/// is the step number) and its edges. Empty with <see cref="Found"/> false when no path fits the depth.
/// </summary>
public sealed record GraphPathDto
{
    public bool Found { get; init; }
    public IReadOnlyList<GraphNodeDto> Nodes { get; init; } = [];
    public IReadOnlyList<GraphEdgeDto> Edges { get; init; } = [];
}
