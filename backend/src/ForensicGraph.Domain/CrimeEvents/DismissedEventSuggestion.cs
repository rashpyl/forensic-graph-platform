namespace ForensicGraph.Domain.CrimeEvents;

/// <summary>
/// A pair of events that an analyst has checked and rejected as a suggested link
/// (<see cref="EventLinkSuggestion"/>). The pair is not suggested again, even after the
/// next run of the batch job. Unordered and stored once, like the suggestion. A dismissal
/// records a decision about a suggestion, not a fact about the events: the events can
/// still be linked by hand.
/// </summary>
public sealed class DismissedEventSuggestion
{
    public const int ReasonMaxLength = 500;
    public const int DismissedByMaxLength = 256;

    public Guid EventAId { get; private set; }
    public Guid EventBId { get; private set; }

    /// <summary>Why the analyst rejected the suggestion (optional).</summary>
    public string? Reason { get; private set; }

    /// <summary>User name of the analyst who dismissed the suggestion.</summary>
    public string DismissedBy { get; private set; } = string.Empty;

    public DateTime DismissedAt { get; private set; }

    private DismissedEventSuggestion()
    {
    }

    public static DismissedEventSuggestion Create(
        Guid eventId,
        Guid otherEventId,
        string? reason,
        string dismissedBy,
        DateTime nowUtc)
    {
        if (eventId == Guid.Empty || otherEventId == Guid.Empty)
        {
            throw new ArgumentException("Event ids must not be empty.", nameof(eventId));
        }

        if (eventId == otherEventId)
        {
            throw new ArgumentException("A suggestion always concerns two different events.", nameof(otherEventId));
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

        var (a, b) = Persons.PersonAssociation.OrderPair(eventId, otherEventId);
        return new DismissedEventSuggestion
        {
            EventAId = a,
            EventBId = b,
            Reason = trimmedReason,
            DismissedBy = trimmedBy,
            DismissedAt = nowUtc,
        };
    }
}
