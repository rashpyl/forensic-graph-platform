using System.Text.Json;
using System.Text.Json.Serialization;
using ForensicGraph.Domain.CrimeEvents;
using ForensicGraph.Domain.Persons;

namespace ForensicGraph.DataGenerator;

/// <summary>
/// What the generator knows but the database does not show directly: the crews,
/// the real associations it left unrecorded, which recorded associations are noise,
/// the event series, the police officers and, if generated, the event chains with their
/// unrecorded links and the decoys. Written as <c>ground_truth.json</c>;
/// the reference for evaluating link prediction later. <see cref="RecordedShare"/> is set
/// only when it differs from <see cref="DatasetGenerator.DefaultRecordedShare"/>, so files of
/// default datasets are unchanged.
/// </summary>
public sealed record GroundTruth(
    int Seed,
    int Events,
    DateTime PeriodStart,
    DateTime PeriodEnd,
    IReadOnlyList<CrewTruth> Crews,
    IReadOnlyList<HiddenAssociation> HiddenAssociations,
    IReadOnlyList<NoiseAssociation> NoiseAssociations,
    IReadOnlyList<SeriesTruth> Series,
    IReadOnlyList<Guid> Officers,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? RecordedShare = null)
{
    /// <summary>Event chains for event-link prediction; <c>null</c> when the dataset has none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<EventChainTruth>? EventChains { get; init; }

    /// <summary>Events that look related but are not; <c>null</c> when the dataset has no chains.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<DecoyTruth>? Decoys { get; init; }

    /// <summary>Share of chain links that are recorded; <c>null</c> when the dataset has no chains.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? EventLinkRecordedShare { get; init; }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);
}

/// <summary>People who commit crimes together; <see cref="Events"/> are ordered by time.</summary>
public sealed record CrewTruth(
    int Id,
    string City,
    EventType PreferredType,
    IReadOnlyList<CrewMember> Members,
    IReadOnlyList<Guid> Events);

/// <summary>
/// A crew member. <see cref="JoinedAt"/> is set only for a late joiner, who takes
/// part in the crew's events from that moment on.
/// </summary>
public sealed record CrewMember(Guid PersonId, DateTime? JoinedAt);

public enum HiddenReason
{
    /// <summary>The investigators never recorded the association.</summary>
    Unrecorded = 1,

    /// <summary>One of the two joined the crew late; the association exists only near the end of the period.</summary>
    LateJoiner = 2,
}

/// <summary>
/// A real association between two crew members that is not in <c>person_associations</c>.
/// <see cref="FirstSeenTogether"/> is when they first appear in the same event, or
/// <c>null</c> if they never do.
/// </summary>
public sealed record HiddenAssociation(
    Guid PersonAId,
    Guid PersonBId,
    int CrewId,
    AssociationType Type,
    HiddenReason Reason,
    DateTime? FirstSeenTogether);

/// <summary>
/// A recorded association that has nothing to do with a crew: family, friends, phone
/// contacts between people outside crews, or between a crew member and an outsider.
/// </summary>
public sealed record NoiseAssociation(Guid PersonAId, Guid PersonBId, AssociationType Type);

/// <summary>Events of one crew with the same type, nearby places and a regular interval, in time order.</summary>
public sealed record SeriesTruth(int Id, int CrewId, EventType EventType, IReadOnlyList<Guid> Events);

/// <summary>Options of <see cref="DatasetGenerator.Generate"/> for event chains.</summary>
/// <param name="LinkRecordedShare">
/// Share of chain links that are recorded as event links (default 0.5). Every link gets
/// one draw, so a lower share records a subset of the links recorded at a higher one, and
/// nothing else in the dataset changes. Links between the episodes of one stalking victim
/// are always recorded, links between victims never.
/// </param>
public sealed record EventChainOptions(double LinkRecordedShare = EventChainOptions.DefaultLinkRecordedShare)
{
    public const double DefaultLinkRecordedShare = 0.5;
}

/// <summary>The kind of an event chain; each one links its events by a different signal.</summary>
public enum ChainScenario
{
    /// <summary>A car is stolen, used for a night burglary and caught speeding nearby minutes later.</summary>
    GetawayCar = 1,

    /// <summary>Phone scams of pensioners with a courier in one car, which is later ticketed in another country.</summary>
    Courier = 2,

    /// <summary>One person harasses several victims from public Wi-Fi in the same cafés, at the same hours.</summary>
    Stalking = 3,

    /// <summary>A distinctive item stolen in a burglary is offered for sale days later.</summary>
    StolenGoods = 4,

    /// <summary>Card fraud against several victims who all used the same skimmed ATM.</summary>
    Skimming = 5,
}

/// <summary>
/// Events that belong together, in time order. <see cref="Links"/> are the links an
/// investigator would draw; the recorded ones are in <c>event_links</c>, the others are
/// what event-link prediction should find. <see cref="Note"/> describes the chain in words
/// (the vehicle, the item, the ATM, or a stalker's hours and places).
/// </summary>
public sealed record EventChainTruth(
    int Id,
    ChainScenario Scenario,
    string Note,
    IReadOnlyList<Guid> Events,
    IReadOnlyList<ChainLink> Links);

/// <summary>A link of a chain, from the earlier event to the later one.</summary>
public sealed record ChainLink(Guid FromEventId, Guid ToEventId, bool Recorded);

/// <summary>What makes a decoy look related to something it has nothing to do with.</summary>
public enum DecoyKind
{
    /// <summary>A common car (make, model, colour) in an event that belongs to no chain.</summary>
    CommonVehicle = 1,

    /// <summary>A night burglary and a speeding car close by within minutes, by chance.</summary>
    NearbyBurglaryAndSpeeding = 2,

    /// <summary>An iPhone, a café or public Wi-Fi in an unrelated theft or harassment complaint.</summary>
    PublicWifiOrPhone = 3,

    /// <summary>The same kind of item stolen or offered for sale, without the distinctive mark.</summary>
    SimilarItem = 4,

    /// <summary>A bank's ATM mentioned in an unrelated fraud.</summary>
    AtmMention = 5,

    /// <summary>A phone scam with a courier and a car that is never seen again.</summary>
    CourierWithoutFollowUp = 6,
}

/// <summary>Events created to look like a chain; for <see cref="DecoyKind.NearbyBurglaryAndSpeeding"/> a pair.</summary>
public sealed record DecoyTruth(DecoyKind Kind, IReadOnlyList<Guid> Events);
