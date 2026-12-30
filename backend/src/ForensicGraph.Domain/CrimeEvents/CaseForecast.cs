namespace ForensicGraph.Domain.CrimeEvents;

/// <summary>
/// The forecast of the next event of one case, written by the ML module's batch job
/// (<c>ml/fgml/forecast/job.py</c>): how likely another event is within 7 and 30 days of the
/// run's moment, and its likely type, time and place (<see cref="Details"/>, JSON). A
/// hypothesis, never a recorded event. Replaced as a whole by every run.
/// </summary>
public sealed class CaseForecast
{
    public int Id { get; private set; }

    /// <summary>The events of the case the forecast was made from, oldest first.</summary>
    public Guid[] EventIds { get; private set; } = [];

    public DateTime LastEventAt { get; private set; }
    public double Probability7 { get; private set; }
    public double Probability30 { get; private set; }
    public string Details { get; private set; } = "{}";
    public int RunId { get; private set; }

    private CaseForecast()
    {
    }

    /// <summary>For tests; in production the rows come from the batch job.</summary>
    public static CaseForecast Create(
        Guid[] eventIds, DateTime lastEventAtUtc, double probability7, double probability30, string details, int runId)
    {
        if (probability7 is < 0 or > 1 || probability30 is < 0 or > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(probability30), "Probabilities must be between 0 and 1.");
        }

        return new CaseForecast
        {
            EventIds = eventIds,
            LastEventAt = lastEventAtUtc,
            Probability7 = probability7,
            Probability30 = probability30,
            Details = details,
            RunId = runId,
        };
    }
}
