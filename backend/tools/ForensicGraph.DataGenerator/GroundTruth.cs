using System.Text.Json;
using System.Text.Json.Serialization;
using ForensicGraph.Domain.CrimeEvents;
using ForensicGraph.Domain.Persons;

namespace ForensicGraph.DataGenerator;

/// <summary>
/// What the generator knows but the database does not show directly: the crews,
/// the real associations it left unrecorded, which recorded associations are noise,
/// the event series and the police officers. Written as <c>ground_truth.json</c>;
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
