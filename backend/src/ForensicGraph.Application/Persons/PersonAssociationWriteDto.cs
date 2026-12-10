using ForensicGraph.Domain.Persons;

namespace ForensicGraph.Application.Persons;

/// <summary>
/// Request payload for creating or updating an association between two persons.
/// The first person comes from the route; the pair itself cannot be changed
/// once created — delete the association and create a new one instead.
/// </summary>
public sealed record PersonAssociationWriteDto
{
    /// <summary>The other person of the pair. Required on create; on update it may be omitted.</summary>
    public Guid? OtherPersonId { get; init; }

    /// <summary>Nullable so that a missing value is reported by the validator instead of defaulting.</summary>
    public AssociationType? Type { get; init; }

    public int Confidence { get; init; }
    public string? Note { get; init; }

    /// <summary>On update, the <c>Version</c> the client last read; a mismatch is rejected with 409. Ignored on create.</summary>
    public uint? Version { get; init; }
}
