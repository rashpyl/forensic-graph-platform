using ForensicGraph.Domain.Persons;

namespace ForensicGraph.Application.Persons;

/// <summary>
/// One association as seen from a given person: the other side of the pair,
/// with their name so the client does not need a second request per row.
/// </summary>
public sealed record PersonAssociationDto
{
    public Guid OtherPersonId { get; init; }
    public string OtherPersonName { get; init; } = string.Empty;
    public AssociationType Type { get; init; }
    public int Confidence { get; init; }
    public string? Note { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime UpdatedAt { get; init; }
    /// <summary>Row version; send it back in the write payload when updating.</summary>
    public uint Version { get; init; }
}
