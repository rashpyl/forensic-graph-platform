using ForensicGraph.Application.Common;

namespace ForensicGraph.Application.Analysis;

/// <summary>
/// The statistics module (specification §3.4) and the case analysis: what an analyst reads
/// about the data as a whole and about one group of linked events. Descriptive only, no
/// prediction.
/// </summary>
public sealed class AnalysisService
{
    /// <summary>Rows of the hotspot and central-person tables.</summary>
    public const int TopRows = 10;

    /// <summary>At most this many events of a case are returned (the rest is reported as truncated).</summary>
    public const int MaxCaseEvents = 500;

    private readonly IAnalysisRepository _repository;

    public AnalysisService(IAnalysisRepository repository)
    {
        _repository = repository;
    }

    public async Task<StatisticsDto> GetStatisticsAsync(StatisticsQuery query, CancellationToken cancellationToken)
    {
        var from = AsUtc(query.From);
        var to = AsUtc(query.To);
        if (from is not null && to is not null && from >= to)
        {
            throw new ValidationFailedException(["'from' must be earlier than 'to'."]);
        }

        // One DbContext: the reads run one after another.
        var totals = await _repository.TotalsAsync(from, to, cancellationToken);
        var byType = await _repository.ByTypeAsync(from, to, cancellationToken);
        var bySeverity = await _repository.BySeverityAsync(from, to, cancellationToken);
        var monthly = Months(await _repository.MonthlyAsync(from, to, cancellationToken));
        var hotspots = await _repository.HotspotsAsync(from, to, TopRows, cancellationToken);

        var network = await _repository.NetworkAsync(cancellationToken);
        var top = NetworkStatistics.TopPersons(network, TopRows);
        var names = await _repository.PersonNamesAsync(top.Select(p => p.PersonId).ToList(), cancellationToken);
        var central = top
            .Select(p => new CentralPersonDto(
                p.PersonId, names.GetValueOrDefault(p.PersonId, "?"), p.Events, p.Associations, p.Events + p.Associations))
            .ToList();

        return new StatisticsDto(from, to, totals, byType, bySeverity, monthly, hotspots, central,
            NetworkStatistics.Components(network));
    }

    /// <summary>
    /// The case of an event: breadth-first search over recorded event links (both directions)
    /// until no new event is found or <see cref="MaxCaseEvents"/> events are collected.
    /// </summary>
    public async Task<CaseDto> GetCaseAsync(Guid eventId, CancellationToken cancellationToken)
    {
        if (!await _repository.EventExistsAsync(eventId, cancellationToken))
        {
            throw new NotFoundException("Event", eventId);
        }

        var found = new HashSet<Guid> { eventId };
        var links = new HashSet<(Guid, Guid)>();
        var frontier = new List<Guid> { eventId };
        var truncated = false;
        while (frontier.Count > 0 && !truncated)
        {
            var next = new List<Guid>();
            foreach (var (a, b) in await _repository.LinksTouchingAsync(frontier, cancellationToken))
            {
                links.Add((a, b));
                foreach (var other in new[] { a, b })
                {
                    if (found.Contains(other))
                    {
                        continue;
                    }

                    if (found.Count == MaxCaseEvents)
                    {
                        truncated = true;
                        break;
                    }

                    found.Add(other);
                    next.Add(other);
                }
            }

            frontier = next;
        }

        var events = (await _repository.CaseEventsAsync(found, cancellationToken))
            .OrderBy(e => e.OccurredAt)
            .ThenBy(e => e.Id)
            .ToList();
        var shownLinks = links.Count(l => found.Contains(l.Item1) && found.Contains(l.Item2));
        return new CaseDto(eventId, events, shownLinks, truncated);
    }

    /// <summary>Every month from the first to the last one with events, empty months as 0.</summary>
    public static IReadOnlyList<MonthCountDto> Months(IReadOnlyList<(int Year, int Month, int Count)> counts)
    {
        if (counts.Count == 0)
        {
            return [];
        }

        var byMonth = counts.ToDictionary(c => new DateOnly(c.Year, c.Month, 1), c => c.Count);
        var first = byMonth.Keys.Min();
        var last = byMonth.Keys.Max();
        var result = new List<MonthCountDto>();
        for (var m = first; m <= last; m = m.AddMonths(1))
        {
            result.Add(new MonthCountDto(m, byMonth.GetValueOrDefault(m)));
        }

        return result;
    }

    private static DateTime? AsUtc(DateTime? value) => value?.Kind switch
    {
        null => null,
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.Value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value!.Value, DateTimeKind.Utc),
    };
}
