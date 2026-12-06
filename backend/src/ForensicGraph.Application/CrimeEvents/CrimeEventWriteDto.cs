using ForensicGraph.Domain.CrimeEvents;

namespace ForensicGraph.Application.CrimeEvents;

/// <summary>
/// Request payload for creating or fully replacing a crime event.
/// Server-managed fields (<c>Id</c>, <c>CreatedAt</c>, <c>UpdatedAt</c>) are intentionally omitted
/// so clients cannot forge them; they are assigned by <see cref="CrimeEventService"/>.
/// </summary>
public sealed record CrimeEventWriteDto
{
    public string Title { get; init; } = string.Empty;

    /// <summary>Required. Nullable only so that a missing value fails validation instead of defaulting.</summary>
    public EventType? EventType { get; init; }

    public string? Description { get; init; }
    public string? Address { get; init; }
    public DateTime OccurredAt { get; init; }
    public int Severity { get; init; }
    public double? Latitude { get; init; }
    public double? Longitude { get; init; }

    /// <summary>On update, the <c>Version</c> the client last read; a mismatch is rejected with 409. Ignored on create.</summary>
    public uint? Version { get; init; }
}
