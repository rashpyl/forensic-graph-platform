using ForensicGraph.Domain.CrimeEvents;

namespace ForensicGraph.Application.Forecasts;

/// <summary>What a forecast says about an event of the case: its summary and place.</summary>
public sealed record ForecastEventRow(
    Guid Id, string Title, EventType EventType, DateTime OccurredAt, Guid? LocationId, string? Address, double? Latitude, double? Longitude);

public interface IForecastRepository
{
    Task<ForecastRun?> LatestRunAsync(CancellationToken cancellationToken);

    /// <summary>Forecasts of cases with any of the events, at least this likely within 30 days, most likely first.</summary>
    Task<IReadOnlyList<CaseForecast>> ForEventsAsync(
        IReadOnlyCollection<Guid> eventIds, double minProbability30, int limit, CancellationToken cancellationToken);

    /// <summary>
    /// The event and all events joined to it by recorded links, directly or through others;
    /// with <paramref name="until"/>, using only events that happened up to that moment.
    /// </summary>
    Task<IReadOnlyList<Guid>> CaseEventIdsAsync(Guid eventId, DateTime? until, CancellationToken cancellationToken);

    Task<IReadOnlyList<ForecastEventRow>> EventsAsync(IReadOnlyCollection<Guid> eventIds, CancellationToken cancellationToken);
}
