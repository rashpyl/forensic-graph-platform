namespace ForensicGraph.Domain.Persons;

/// <summary>
/// A pair of persons that an analyst has checked and rejected as a suggested association.
/// The pair is not suggested again. Like <see cref="PersonAssociation"/>, the pair is
/// unordered and stored once, with the smaller id in <see cref="PersonAId"/>.
/// A dismissal records a decision about a suggestion, not a fact about the persons:
/// an association can still be recorded for the pair by hand.
/// </summary>
public sealed class DismissedSuggestion
{
    public const int ReasonMaxLength = 500;
    public const int DismissedByMaxLength = 256;

    public Guid PersonAId { get; private set; }
    public Guid PersonBId { get; private set; }

    /// <summary>Why the analyst rejected the suggestion (optional).</summary>
    public string? Reason { get; private set; }

    /// <summary>User name of the analyst who dismissed the suggestion.</summary>
    public string DismissedBy { get; private set; } = string.Empty;

    public DateTime DismissedAt { get; private set; }

    private DismissedSuggestion()
    {
    }

    public static DismissedSuggestion Create(
        Guid personId,
        Guid otherPersonId,
        string? reason,
        string dismissedBy,
        DateTime nowUtc)
    {
        if (personId == Guid.Empty || otherPersonId == Guid.Empty)
        {
            throw new ArgumentException("Person ids must not be empty.", nameof(personId));
        }

        if (personId == otherPersonId)
        {
            throw new ArgumentException("A suggestion always concerns two different persons.", nameof(otherPersonId));
        }

        if (string.IsNullOrWhiteSpace(dismissedBy))
        {
            throw new ArgumentException("The user who dismissed the suggestion must be known.", nameof(dismissedBy));
        }

        var trimmedBy = dismissedBy.Trim();
        if (trimmedBy.Length > DismissedByMaxLength)
        {
            throw new ArgumentException(
                $"User name must be at most {DismissedByMaxLength} characters.", nameof(dismissedBy));
        }

        var trimmedReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (trimmedReason is { Length: > ReasonMaxLength })
        {
            throw new ArgumentException($"Reason must be at most {ReasonMaxLength} characters.", nameof(reason));
        }

        if (nowUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("nowUtc must be a UTC DateTime.", nameof(nowUtc));
        }

        var (a, b) = PersonAssociation.OrderPair(personId, otherPersonId);
        return new DismissedSuggestion
        {
            PersonAId = a,
            PersonBId = b,
            Reason = trimmedReason,
            DismissedBy = trimmedBy,
            DismissedAt = nowUtc,
        };
    }
}
