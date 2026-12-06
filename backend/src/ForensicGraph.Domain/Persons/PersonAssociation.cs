namespace ForensicGraph.Domain.Persons;

/// <summary>
/// A known relationship between two persons: the <c>PERSON_ASSOCIATED_WITH_PERSON</c>
/// edge of the graph. The relationship is undirected, so each pair is stored once,
/// with the smaller id in <see cref="PersonAId"/>; the database enforces the order
/// with a check constraint, which also rules out a second row for the reversed pair.
/// </summary>
public sealed class PersonAssociation
{
    public const int MinConfidence = 1;
    public const int MaxConfidence = 5;
    public const int NoteMaxLength = 500;

    public Guid PersonAId { get; private set; }
    public Guid PersonBId { get; private set; }
    public AssociationType Type { get; private set; }

    /// <summary>How sure the investigator is: 1 (unconfirmed lead) to 5 (confirmed).</summary>
    public int Confidence { get; private set; }

    public string? Note { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    /// <summary>PostgreSQL <c>xmin</c>: changes on every update and is used to detect concurrent edits.</summary>
    public uint Version { get; private set; }

    private PersonAssociation()
    {
    }

    public static PersonAssociation Create(
        Guid personId,
        Guid otherPersonId,
        AssociationType type,
        int confidence,
        string? note,
        DateTime nowUtc)
    {
        if (personId == Guid.Empty || otherPersonId == Guid.Empty)
        {
            throw new ArgumentException("Person ids must not be empty.", nameof(personId));
        }

        if (personId == otherPersonId)
        {
            throw new ArgumentException("A person cannot be associated with themselves.", nameof(otherPersonId));
        }

        var (a, b) = OrderPair(personId, otherPersonId);
        var association = new PersonAssociation { PersonAId = a, PersonBId = b };
        association.Apply(type, confidence, note, nowUtc);
        association.CreatedAt = association.UpdatedAt;
        return association;
    }

    public void Update(AssociationType type, int confidence, string? note, DateTime nowUtc) =>
        Apply(type, confidence, note, nowUtc);

    /// <summary>The id of the other person in the pair.</summary>
    public Guid OtherThan(Guid personId)
    {
        if (personId == PersonAId)
        {
            return PersonBId;
        }

        if (personId == PersonBId)
        {
            return PersonAId;
        }

        throw new ArgumentException("The person is not part of this association.", nameof(personId));
    }

    /// <summary>
    /// Puts the smaller id first. <see cref="Guid.CompareTo(Guid)"/> orders ids the same
    /// way as PostgreSQL compares <c>uuid</c> values, so the check constraint holds.
    /// </summary>
    public static (Guid A, Guid B) OrderPair(Guid x, Guid y) => x.CompareTo(y) < 0 ? (x, y) : (y, x);

    private void Apply(AssociationType type, int confidence, string? note, DateTime nowUtc)
    {
        if (!Enum.IsDefined(type))
        {
            throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown association type.");
        }

        if (confidence is < MinConfidence or > MaxConfidence)
        {
            throw new ArgumentOutOfRangeException(
                nameof(confidence), confidence, $"Confidence must be between {MinConfidence} and {MaxConfidence}.");
        }

        var trimmed = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (trimmed is { Length: > NoteMaxLength })
        {
            throw new ArgumentException($"Note must be at most {NoteMaxLength} characters.", nameof(note));
        }

        Type = type;
        Confidence = confidence;
        Note = trimmed;
        UpdatedAt = nowUtc.Kind switch
        {
            DateTimeKind.Utc => nowUtc,
            DateTimeKind.Local => nowUtc.ToUniversalTime(),
            _ => throw new ArgumentException("nowUtc must be a UTC DateTime.", nameof(nowUtc)),
        };
    }
}
