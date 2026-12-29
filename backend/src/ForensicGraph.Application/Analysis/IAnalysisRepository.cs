using ForensicGraph.Domain.CrimeEvents;

namespace ForensicGraph.Application.Analysis;

/// <summary>Reads for <see cref="AnalysisService"/>. Event-based reads take the period <c>[from, to)</c>; null is open.</summary>
public interface IAnalysisRepository
{
    Task<StatisticsTotalsDto> TotalsAsync(DateTime? from, DateTime? to, CancellationToken cancellationToken);

    Task<IReadOnlyList<TypeCountDto>> ByTypeAsync(DateTime? from, DateTime? to, CancellationToken cancellationToken);

    Task<IReadOnlyList<SeverityCountDto>> BySeverityAsync(DateTime? from, DateTime? to, CancellationToken cancellationToken);

    /// <summary>Event counts per (year, month) in UTC, only months with events.</summary>
    Task<IReadOnlyList<(int Year, int Month, int Count)>> MonthlyAsync(DateTime? from, DateTime? to, CancellationToken cancellationToken);

    Task<IReadOnlyList<HotspotDto>> HotspotsAsync(DateTime? from, DateTime? to, int limit, CancellationToken cancellationToken);

    /// <summary>The whole network for <see cref="NetworkStatistics"/>.</summary>
    Task<NetworkData> NetworkAsync(CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<Guid, string>> PersonNamesAsync(IReadOnlyCollection<Guid> personIds, CancellationToken cancellationToken);

    /// <summary>The recorded links touching any of <paramref name="eventIds"/>, as (from, to).</summary>
    Task<IReadOnlyList<(Guid From, Guid To)>> LinksTouchingAsync(IReadOnlyCollection<Guid> eventIds, CancellationToken cancellationToken);

    Task<IReadOnlyList<CaseEventDto>> CaseEventsAsync(IReadOnlyCollection<Guid> eventIds, CancellationToken cancellationToken);

    Task<bool> EventExistsAsync(Guid eventId, CancellationToken cancellationToken);
}

/// <summary>
/// The network of events and persons: every event, every person who is not only an officer,
/// participations in any role but officer (one per person and event), event links and associations.
/// </summary>
public sealed record NetworkData(
    IReadOnlyList<Guid> Events,
    IReadOnlyList<Guid> Persons,
    IReadOnlyList<(Guid EventId, Guid PersonId)> Participations,
    IReadOnlyList<(Guid From, Guid To)> EventLinks,
    IReadOnlyList<(Guid PersonA, Guid PersonB)> Associations);
