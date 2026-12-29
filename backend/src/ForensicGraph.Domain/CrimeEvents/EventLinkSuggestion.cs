namespace ForensicGraph.Domain.CrimeEvents;

/// <summary>
/// A suggested link between two events, written by the batch job of the ML module
/// (<c>ml/fgml/events/suggest.py</c>) and only read by the application. It is a
/// hypothesis, not a recorded fact: confirming it creates an ordinary <see cref="EventLink"/>.
/// The pair is unordered and stored once, with the smaller id in <see cref="EventAId"/>
/// (the order of <see cref="Persons.PersonAssociation.OrderPair"/>).
/// </summary>
public sealed class EventLinkSuggestion
{
    public Guid EventAId { get; private set; }
    public Guid EventBId { get; private set; }

    /// <summary>Probability from the model, 0 to 1.</summary>
    public double Probability { get; private set; }

    /// <summary>
    /// JSON written by the job: <c>{"factors": [{"factor", "effect", "text"}], "sharedWords": [...]}</c>,
    /// the feature groups that moved the probability most, strongest first.
    /// </summary>
    public string Explanation { get; private set; } = "{}";

    public int ModelRunId { get; private set; }

    private EventLinkSuggestion()
    {
    }

    /// <summary>For tests and seeding; in production the rows come from the batch job.</summary>
    public static EventLinkSuggestion Create(Guid eventId, Guid otherEventId, double probability, string explanation, int modelRunId)
    {
        if (eventId == otherEventId)
        {
            throw new ArgumentException("A suggestion always concerns two different events.", nameof(otherEventId));
        }

        if (probability is < 0 or > 1 || double.IsNaN(probability))
        {
            throw new ArgumentOutOfRangeException(nameof(probability), "Probability must be between 0 and 1.");
        }

        var (a, b) = Persons.PersonAssociation.OrderPair(eventId, otherEventId);
        return new EventLinkSuggestion
        {
            EventAId = a,
            EventBId = b,
            Probability = probability,
            Explanation = explanation,
            ModelRunId = modelRunId,
        };
    }
}
