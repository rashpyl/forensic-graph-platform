namespace ForensicGraph.Domain.CrimeEvents;

/// <summary>
/// One run of the event-link batch job: when it ran, on how many examples the model was
/// trained, and its standardised coefficients (JSON). Written by the job, read by the
/// application to show how current the suggestions are.
/// </summary>
public sealed class EventLinkModelRun
{
    public int Id { get; private set; }
    public DateTime ComputedAt { get; private set; }
    public string ModelVersion { get; private set; } = string.Empty;
    public int TrainingPositives { get; private set; }
    public int TrainingNegatives { get; private set; }
    public int Candidates { get; private set; }
    public int Suggestions { get; private set; }
    public string Coefficients { get; private set; } = "{}";

    private EventLinkModelRun()
    {
    }

    /// <summary>For tests and seeding; in production the rows come from the batch job.</summary>
    public static EventLinkModelRun Create(
        DateTime computedAtUtc, string modelVersion, int trainingPositives, int trainingNegatives, int candidates, int suggestions)
    {
        if (computedAtUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("computedAtUtc must be a UTC DateTime.", nameof(computedAtUtc));
        }

        return new EventLinkModelRun
        {
            ComputedAt = computedAtUtc,
            ModelVersion = modelVersion,
            TrainingPositives = trainingPositives,
            TrainingNegatives = trainingNegatives,
            Candidates = candidates,
            Suggestions = suggestions,
        };
    }
}
