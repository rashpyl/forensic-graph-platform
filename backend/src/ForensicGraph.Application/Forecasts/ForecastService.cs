using System.Text.Json;
using ForensicGraph.Application.Common;
using ForensicGraph.Application.CrimeEvents;
using ForensicGraph.Application.EventSuggestions;
using ForensicGraph.Domain.CrimeEvents;

namespace ForensicGraph.Application.Forecasts;

/// <summary>
/// Forecasts of the next event of a case. The ML module's batch job learns from the history of
/// all cases and stores one forecast per case (<c>ml/fgml/forecast/job.py</c>); this service
/// reads them and compares them with the case as it is now:
/// <list type="bullet">
/// <item>a forecast is <b>stale</b> when the links recorded since give the case other events
/// than it was made from;</item>
/// <item>when an event joined the case after the forecast's moment, it is returned next to the
/// forecast, so the two can be compared.</item>
/// </list>
/// Forecasts are hypotheses and are never turned into events.
/// </summary>
public sealed class ForecastService
{
    /// <summary>From this probability within 30 days a next event is drawn in the graph (ml/README.md, Forecast).</summary>
    public const double LikelyProbability = 0.1;

    public const int MaxGraphEvents = 300;

    /// <summary>At most this many possible next events are drawn at once.</summary>
    public const int MaxGraphForecasts = 10;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly IForecastRepository _repository;
    private readonly ICrimeEventRepository _events;

    public ForecastService(IForecastRepository repository, ICrimeEventRepository events)
    {
        _repository = repository;
        _events = events;
    }

    public async Task<EventForecastDto> ForEventAsync(Guid eventId, CancellationToken cancellationToken)
    {
        if (!await _events.ExistsAsync(eventId, cancellationToken))
        {
            throw new NotFoundException(nameof(CrimeEvent), eventId);
        }

        var run = await _repository.LatestRunAsync(cancellationToken);
        if (run is null)
        {
            return new EventForecastDto(null, null);
        }

        // Through the whole case: the event itself may have happened after the forecast's moment.
        var caseIds = await _repository.CaseEventIdsAsync(eventId, null, cancellationToken);
        var forecasts = await _repository.ForEventsAsync(caseIds, 0, 1, cancellationToken);
        return new EventForecastDto(
            ToDto(run),
            forecasts.Count == 0 ? null : await ToDtoAsync(forecasts[0], run, cancellationToken));
    }

    /// <summary>The likely next events of the cases of the given events (those shown in the graph).</summary>
    public async Task<GraphForecastsDto> ForGraphAsync(IReadOnlyCollection<Guid> eventIds, CancellationToken cancellationToken)
    {
        var distinct = eventIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (distinct.Count > MaxGraphEvents)
        {
            throw new ValidationFailedException(new[] { $"At most {MaxGraphEvents} events can be given." });
        }

        var run = await _repository.LatestRunAsync(cancellationToken);
        if (run is null || distinct.Count == 0)
        {
            return new GraphForecastsDto(run is null ? null : ToDto(run), Array.Empty<CaseForecastDto>());
        }

        var result = new List<CaseForecastDto>();
        foreach (var f in await _repository.ForEventsAsync(distinct, LikelyProbability, MaxGraphForecasts, cancellationToken))
        {
            result.Add(await ToDtoAsync(f, run, cancellationToken));
        }

        return new GraphForecastsDto(ToDto(run), result);
    }

    private async Task<CaseForecastDto> ToDtoAsync(CaseForecast f, ForecastRun run, CancellationToken cancellationToken)
    {
        var then = await _repository.CaseEventIdsAsync(f.EventIds[^1], run.AsOf, cancellationToken);
        var now = await _repository.CaseEventIdsAsync(f.EventIds[^1], null, cancellationToken);
        var details = Parse(f.Details);

        var wanted = now.Concat(details.Places.Select(p => p.EventId)).Distinct().ToList();
        var rows = (await _repository.EventsAsync(wanted, cancellationToken)).ToDictionary(r => r.Id);
        var followUp = now
            .Where(rows.ContainsKey)
            .Select(id => rows[id])
            .Where(r => r.OccurredAt > run.AsOf)
            .OrderBy(r => r.OccurredAt).ThenBy(r => r.Id)
            .FirstOrDefault();

        return new CaseForecastDto(
            f.EventIds,
            f.LastEventAt,
            f.Probability7,
            f.Probability30,
            f.Probability30 >= LikelyProbability,
            details.Types.Where(t => Enum.IsDefined((EventType)t.Type))
                .Select(t => new ForecastTypeDto((EventType)t.Type, t.Probability)).ToList(),
            details.Hours.Count == 24 ? details.Hours : [],
            details.Weekdays.Count == 7 ? details.Weekdays : [],
            details.Places.Where(p => rows.ContainsKey(p.EventId))
                .Select(p => (p, row: rows[p.EventId]))
                .Select(x => new ForecastPlaceDto(
                    x.p.EventId, x.row.LocationId, x.row.Address, x.row.Latitude, x.row.Longitude, x.p.Visits, x.p.Share))
                .ToList(),
            details.RadiusKm,
            details.Factors,
            !then.ToHashSet().SetEquals(f.EventIds),
            followUp is null
                ? null
                : new ForecastFollowUpDto(followUp.Id, followUp.Title, followUp.EventType, followUp.OccurredAt, followUp.Address));
    }

    private static ForecastRunDto ToDto(ForecastRun r) =>
        new(r.ComputedAt, r.AsOf, r.TimeZone, r.ModelVersion, r.Snapshots, r.Continued, r.Transitions);

    private static Stored Parse(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<Stored>(json, Json) ?? new Stored();
        }
        catch (JsonException)
        {
            // A malformed row from the job should not break the page; only the probabilities are shown.
            return new Stored();
        }
    }

    /// <summary>The JSON the job writes; missing parts stay empty.</summary>
    private sealed class Stored
    {
        public List<StoredType> Types { get; set; } = new();
        public List<double> Hours { get; set; } = new();
        public List<double> Weekdays { get; set; } = new();
        public List<StoredPlace> Places { get; set; } = new();
        public double? RadiusKm { get; set; }
        public List<SuggestionFactorDto> Factors { get; set; } = new();
    }

    private sealed class StoredType
    {
        public int Type { get; set; }
        public double Probability { get; set; }
    }

    private sealed class StoredPlace
    {
        public Guid EventId { get; set; }
        public int Visits { get; set; }
        public double Share { get; set; }
    }
}
