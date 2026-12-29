using ForensicGraph.Domain.CrimeEvents;

namespace ForensicGraph.Application.Analysis;

/// <summary>Counts of the whole database; <see cref="Events"/> only within the period asked for.</summary>
public sealed record StatisticsTotalsDto(int Events, int Persons, int Locations, int EventLinks, int Associations);

public sealed record TypeCountDto(EventType Type, int Count);

public sealed record SeverityCountDto(int Severity, int Count);

/// <summary>Events in one calendar month (UTC); <see cref="Month"/> is its first day.</summary>
public sealed record MonthCountDto(DateOnly Month, int Count);

/// <summary>A place with many events: the place, its number of events and its most common event type.</summary>
public sealed record HotspotDto(
    Guid LocationId, string? Address, double Latitude, double Longitude, int Events, EventType TopType);

/// <summary>
/// A person with many connections: the events they take part in (any role but officer),
/// their recorded associations, and the sum of the two — their degree in the network.
/// </summary>
public sealed record CentralPersonDto(Guid PersonId, string Name, int Events, int Associations, int Degree);

/// <summary>Components with a size in <c>[From, To]</c> (<c>To</c> null: no upper bound).</summary>
public sealed record ComponentSizeDto(int From, int? To, int Components, int Nodes);

/// <summary>
/// Connected components of the network of events and persons (participation in any role but
/// officer, event links, associations; places are not edges). <see cref="Isolated"/> counts the
/// single-node components.
/// </summary>
public sealed record ComponentsDto(int Nodes, int Count, int Largest, int Isolated, IReadOnlyList<ComponentSizeDto> Sizes);

public sealed record StatisticsDto(
    DateTime? From,
    DateTime? To,
    StatisticsTotalsDto Totals,
    IReadOnlyList<TypeCountDto> ByType,
    IReadOnlyList<SeverityCountDto> BySeverity,
    IReadOnlyList<MonthCountDto> Monthly,
    IReadOnlyList<HotspotDto> Hotspots,
    IReadOnlyList<CentralPersonDto> CentralPersons,
    ComponentsDto Components);

/// <summary>Query of <c>GET /api/statistics</c>: an optional period of event time (UTC, <c>to</c> exclusive).</summary>
public sealed class StatisticsQuery
{
    public DateTime? From { get; init; }
    public DateTime? To { get; init; }
}

/// <summary>An event of a case, with what the case analysis needs: time, type and place.</summary>
public sealed record CaseEventDto(
    Guid Id,
    string Title,
    EventType EventType,
    DateTime OccurredAt,
    int Severity,
    Guid? LocationId,
    string? Address,
    double? Latitude,
    double? Longitude);

/// <summary>
/// The case of an event: all events joined to it by recorded event links, directly or through
/// other events, oldest first. <see cref="Truncated"/> is true when the case has more than
/// the returned events.
/// </summary>
public sealed record CaseDto(Guid EventId, IReadOnlyList<CaseEventDto> Events, int Links, bool Truncated);
