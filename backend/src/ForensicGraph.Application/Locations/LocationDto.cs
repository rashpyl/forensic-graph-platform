using ForensicGraph.Domain.CrimeEvents;

namespace ForensicGraph.Application.Locations;

/// <summary>
/// A place with the events attached to it: the <c>EVENT_LOCATED_AT</c>
/// neighbourhood of a <c>Location</c> node, used by the event panel.
/// </summary>
public sealed record LocationDto
{
    public Guid Id { get; init; }
    public double Latitude { get; init; }
    public double Longitude { get; init; }
    public string? Address { get; init; }

    /// <summary>All events at this place, newest first.</summary>
    public IReadOnlyList<LocationEventDto> Events { get; init; } = Array.Empty<LocationEventDto>();
}

/// <summary>Short summary of an event, enough for a list row.</summary>
public sealed record LocationEventDto
{
    public Guid Id { get; init; }
    public string Title { get; init; } = string.Empty;
    public EventType EventType { get; init; }
    public DateTime OccurredAt { get; init; }
    public int Severity { get; init; }
}
