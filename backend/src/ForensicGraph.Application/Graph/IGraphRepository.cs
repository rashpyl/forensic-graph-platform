using ForensicGraph.Domain.CrimeEvents;
using ForensicGraph.Domain.Persons;

namespace ForensicGraph.Application.Graph;

/// <summary>
/// Read-only graph queries over the <c>graph_edges</c> view. Every query has a time limit;
/// exceeding it throws <see cref="Common.QueryTimeoutException"/>.
/// </summary>
public interface IGraphRepository
{
    Task<bool> ExistsAsync(GraphNodeRef node, CancellationToken cancellationToken);

    /// <summary>
    /// Nodes reachable from <paramref name="start"/> in at most <paramref name="maxDepth"/>
    /// edges, each with its shortest distance; nearest first, at most <paramref name="take"/>.
    /// </summary>
    Task<IReadOnlyList<GraphWalkRow>> WalkAsync(
        GraphNodeRef start, int maxDepth, int take, CancellationToken cancellationToken);

    /// <summary>
    /// Every neighbour of every node in <paramref name="frontier"/>: one row per distinct
    /// (node, neighbour) pair, in a fixed order so the search result is repeatable. With
    /// <paramref name="skip"/>, places and officer-only persons are left out as neighbours.
    /// </summary>
    Task<IReadOnlyList<GraphStepRow>> ExpandAsync(
        IReadOnlyCollection<GraphNodeRef> frontier, SkipPlacesAndOfficers? skip, CancellationToken cancellationToken);

    Task<GraphNodeData> GetNodesAsync(IReadOnlyCollection<GraphNodeRef> nodes, CancellationToken cancellationToken);

    /// <summary>
    /// Stored relations between the given nodes: one row per role and per link direction,
    /// collapsed by <see cref="GraphService"/>. <c>locatedAt</c> comes from
    /// <see cref="GraphEventRow.LocationId"/>.
    /// </summary>
    Task<GraphEdgeData> GetEdgesAsync(IReadOnlyCollection<GraphNodeRef> nodes, CancellationToken cancellationToken);

    /// <summary>Number of distinct neighbours of each node in the whole graph.</summary>
    Task<IReadOnlyDictionary<GraphNodeRef, int>> CountNeighboursAsync(
        IReadOnlyCollection<GraphNodeRef> nodes, CancellationToken cancellationToken);
}

public sealed record GraphWalkRow(GraphNodeRef Node, int Depth);

public sealed record GraphStepRow(GraphNodeRef From, GraphNodeRef To);

/// <summary>
/// Leave out locations and persons whose every event role is Officer, except the nodes in
/// <paramref name="Except"/> (the ends of the path).
/// </summary>
public sealed record SkipPlacesAndOfficers(IReadOnlyCollection<GraphNodeRef> Except);

public sealed record GraphEventRow(
    Guid Id, string Title, EventType EventType, int Severity, DateTime OccurredAt, Guid? LocationId);

public sealed record GraphPersonRow(Guid Id, string FirstName, string LastName);

public sealed record GraphLocationRow(Guid Id, double Latitude, double Longitude, string? Address, int EventCount);

public sealed record GraphNodeData(
    IReadOnlyList<GraphEventRow> Events,
    IReadOnlyList<GraphPersonRow> Persons,
    IReadOnlyList<GraphLocationRow> Locations);

public sealed record GraphEdgeData(
    IReadOnlyList<EventPerson> Involvements,
    IReadOnlyList<EventLink> Links,
    IReadOnlyList<PersonAssociation> Associations);
