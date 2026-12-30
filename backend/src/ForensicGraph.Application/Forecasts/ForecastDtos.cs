using ForensicGraph.Application.EventSuggestions;
using ForensicGraph.Domain.CrimeEvents;

namespace ForensicGraph.Application.Forecasts;

/// <summary>The run a forecast comes from; <see cref="AsOf"/> is the moment it looks ahead from.</summary>
public sealed record ForecastRunDto(
    DateTime ComputedAt, DateTime AsOf, string TimeZone, string ModelVersion, int Snapshots, int Continued, int NextEvents);

public sealed record ForecastTypeDto(EventType Type, double Probability);

/// <summary>A place the case has used, ranked: <see cref="Share"/> is its weight among the case's places.</summary>
public sealed record ForecastPlaceDto(
    Guid EventId, Guid? LocationId, string? Address, double? Latitude, double? Longitude, int Visits, double Share);

/// <summary>An event that joined the case after the forecast's moment.</summary>
public sealed record ForecastFollowUpDto(Guid Id, string Title, EventType EventType, DateTime OccurredAt, string? Address);

/// <summary>
/// The possible next event of a case. The type, hours, weekdays and places describe that event
/// <i>if</i> there is one; the two probabilities say how likely it is at all.
/// </summary>
public sealed record CaseForecastDto(
    IReadOnlyList<Guid> CaseEventIds,
    DateTime LastEventAt,
    double Probability7,
    double Probability30,
    bool IsLikely,
    IReadOnlyList<ForecastTypeDto> Types,
    IReadOnlyList<double> Hours,
    IReadOnlyList<double> Weekdays,
    IReadOnlyList<ForecastPlaceDto> Places,
    double? RadiusKm,
    IReadOnlyList<SuggestionFactorDto> Factors,
    bool IsStale,
    ForecastFollowUpDto? FollowedBy);

/// <summary>Null <see cref="Run"/>: the job has not run. Null <see cref="Forecast"/>: the event had no case then.</summary>
public sealed record EventForecastDto(ForecastRunDto? Run, CaseForecastDto? Forecast);

/// <summary>Forecasts of the cases shown in the graph, most likely first.</summary>
public sealed record GraphForecastsDto(ForecastRunDto? Run, IReadOnlyList<CaseForecastDto> Forecasts);
