namespace ForensicGraph.Benchmark;

/// <summary>Percentiles of a set of measured times, in milliseconds.</summary>
public sealed record TimeSummary(int Count, double P50, double P95, double Max)
{
    /// <summary>The summary of <paramref name="milliseconds"/>, or <c>null</c> when there are none.</summary>
    public static TimeSummary? Of(IEnumerable<double> milliseconds)
    {
        var sorted = milliseconds.Order().ToArray();
        return sorted.Length == 0
            ? null
            : new TimeSummary(sorted.Length, Percentile(sorted, 50), Percentile(sorted, 95), sorted[^1]);
    }

    /// <summary>
    /// Nearest-rank percentile: the smallest value that at least <paramref name="percent"/>
    /// per cent of the values do not exceed. Always one of the measured values.
    /// </summary>
    public static double Percentile(IReadOnlyList<double> sorted, double percent)
    {
        ArgumentOutOfRangeException.ThrowIfZero(sorted.Count);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(percent);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(percent, 100);

        var rank = (int)Math.Ceiling(percent / 100 * sorted.Count);
        return sorted[rank - 1];
    }
}
