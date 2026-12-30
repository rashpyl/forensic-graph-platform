namespace ForensicGraph.Domain.CrimeEvents;

/// <summary>
/// One run of the forecast batch job. <see cref="AsOf"/> is the moment the forecasts are made
/// from: the model used nothing that happened later.
/// </summary>
public sealed class ForecastRun
{
    public int Id { get; private set; }
    public DateTime ComputedAt { get; private set; }
    public DateTime AsOf { get; private set; }

    /// <summary>The zone the forecast hours and weekdays are counted in (IANA name).</summary>
    public string TimeZone { get; private set; } = string.Empty;

    public string ModelVersion { get; private set; } = string.Empty;

    /// <summary>Past states of cases the model learned from, and how many got another event within 30 days.</summary>
    public int Snapshots { get; private set; }
    public int Continued { get; private set; }

    /// <summary>Past next events of cases, from which type, time and place were learned.</summary>
    public int Transitions { get; private set; }

    public int Cases { get; private set; }
    public string Coefficients { get; private set; } = "{}";

    private ForecastRun()
    {
    }

    /// <summary>For tests; in production the rows come from the batch job.</summary>
    public static ForecastRun Create(
        DateTime computedAtUtc, DateTime asOfUtc, string timeZone, string modelVersion, int snapshots, int continued, int transitions, int cases) =>
        new()
        {
            ComputedAt = computedAtUtc,
            AsOf = asOfUtc,
            TimeZone = timeZone,
            ModelVersion = modelVersion,
            Snapshots = snapshots,
            Continued = continued,
            Transitions = transitions,
            Cases = cases,
        };
}
