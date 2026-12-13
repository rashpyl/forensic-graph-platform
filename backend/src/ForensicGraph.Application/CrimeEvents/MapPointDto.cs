using ForensicGraph.Domain.CrimeEvents;

namespace ForensicGraph.Application.CrimeEvents;

/// <summary>
/// The few fields the map needs to draw and filter one marker. The full event is loaded
/// with <c>GET /api/events/{id}</c> only when the marker is clicked.
/// </summary>
public sealed record MapPointDto
{
    public Guid Id { get; init; }
    public string Title { get; init; } = string.Empty;
    public double Latitude { get; init; }
    public double Longitude { get; init; }
    public int Severity { get; init; }
    public EventType EventType { get; init; }
    public DateTime OccurredAt { get; init; }
    public string? Address { get; init; }
}

/// <summary>
/// Response of <c>GET /api/events/map-points</c>. <see cref="Truncated"/> is true when more
/// than <see cref="MapPointsQuery.MaxPoints"/> events matched and only the newest were returned.
/// </summary>
public sealed record MapPointsResult(IReadOnlyList<MapPointDto> Items, bool Truncated);

/// <summary>
/// Query parameters accepted by <c>GET /api/events/map-points</c>. All are optional.
/// Unlike <see cref="CrimeEventListQuery"/> there is no paging: the map needs every marker
/// at once, so the result is only capped at <see cref="MaxPoints"/>.
/// </summary>
public sealed record MapPointsQuery
{
    /// <summary>Upper bound on returned points; keeps the response and the browser responsive.</summary>
    public const int MaxPoints = 50_000;

    public DateTime? From { get; init; }
    public DateTime? To { get; init; }

    /// <summary>
    /// Only events of these types (<c>?types=theft&amp;types=fraud</c>).
    /// Missing or empty means all types.
    /// </summary>
    public IReadOnlyList<EventType>? Types { get; init; }
}
