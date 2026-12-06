using ForensicGraph.Domain.CrimeEvents;

namespace ForensicGraph.Application.CrimeEvents;

/// <summary>
/// Full response payload for a single crime event, including server-managed fields.
/// </summary>
public sealed record CrimeEventDto
{
    public Guid Id { get; init; }
    public string Title { get; init; } = string.Empty;
    public EventType EventType { get; init; }
    public string? Description { get; init; }
    public string? Address { get; init; }
    public DateTime OccurredAt { get; init; }
    public int Severity { get; init; }
    public double? Latitude { get; init; }
    public double? Longitude { get; init; }

    /// <summary>The location node the event is attached to; absent when the event has no coordinates.</summary>
    public Guid? LocationId { get; init; }

    public IReadOnlyList<EventPersonDto> Persons { get; init; } = Array.Empty<EventPersonDto>();
    public IReadOnlyList<EventLinkDto> Links { get; init; } = Array.Empty<EventLinkDto>();
    public DateTime CreatedAt { get; init; }
    public DateTime UpdatedAt { get; init; }
    /// <summary>Row version; send it back in the write payload when updating.</summary>
    public uint Version { get; init; }
}
