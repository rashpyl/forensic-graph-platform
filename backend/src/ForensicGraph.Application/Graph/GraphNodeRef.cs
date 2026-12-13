using ForensicGraph.Application.Common;

namespace ForensicGraph.Application.Graph;

/// <summary>Node type names used in graph ids and in the <c>graph_edges</c> view.</summary>
public static class GraphNodeTypes
{
    public const string Event = "event";
    public const string Person = "person";
    public const string Location = "location";
}

/// <summary>Edge type names used in the API and in the <c>graph_edges</c> view.</summary>
public static class GraphEdgeTypes
{
    public const string InvolvedIn = "involvedIn";
    public const string LinkedTo = "linkedTo";
    public const string LocatedAt = "locatedAt";
    public const string AssociatedWith = "associatedWith";
}

/// <summary>
/// A graph node: its type and the id of the underlying row. The API writes it as
/// <c>"{type}:{guid}"</c>, so ids from different tables never collide.
/// </summary>
public readonly record struct GraphNodeRef(string Type, Guid EntityId)
{
    public static GraphNodeRef Event(Guid id) => new(GraphNodeTypes.Event, id);
    public static GraphNodeRef Person(Guid id) => new(GraphNodeTypes.Person, id);
    public static GraphNodeRef Location(Guid id) => new(GraphNodeTypes.Location, id);

    /// <summary>
    /// Parses <c>"{type}:{guid}"</c>. Throws <see cref="ValidationFailedException"/> (400)
    /// for an unknown type or a malformed id.
    /// </summary>
    public static GraphNodeRef Parse(string? value)
    {
        var separator = value?.IndexOf(':') ?? -1;
        if (separator > 0
            && value![..separator] is GraphNodeTypes.Event or GraphNodeTypes.Person or GraphNodeTypes.Location
            && Guid.TryParse(value.AsSpan(separator + 1), out var id))
        {
            return new GraphNodeRef(value[..separator], id);
        }

        throw new ValidationFailedException(
            ["Node must look like 'event:{id}', 'person:{id}' or 'location:{id}'."]);
    }

    public override string ToString() => $"{Type}:{EntityId}";
}
