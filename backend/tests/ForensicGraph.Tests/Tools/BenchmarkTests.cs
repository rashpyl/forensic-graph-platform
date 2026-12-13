using ForensicGraph.Benchmark;

namespace ForensicGraph.Tests.Tools;

public sealed class BenchmarkTests
{
    [Fact]
    public void Percentiles_use_the_nearest_rank()
    {
        var oneToTwenty = Enumerable.Range(1, 20).Select(i => (double)i).Reverse();

        Assert.Equal(new TimeSummary(20, 10, 19, 20), TimeSummary.Of(oneToTwenty));
        Assert.Equal(new TimeSummary(1, 7, 7, 7), TimeSummary.Of([7.0]));
        Assert.Null(TimeSummary.Of([]));
    }

    [Fact]
    public void Dataset_name_ends_at_the_first_equals_sign()
    {
        var options = BenchmarkArguments.Parse(
            ["--dataset", "1k=Host=a;Database=one", "--dataset", "50k=Host=b", "--samples", "5"]);

        Assert.Equal(
            [new BenchmarkDataset("1k", "Host=a;Database=one"), new BenchmarkDataset("50k", "Host=b")],
            options!.Datasets);
        Assert.Equal(5, options.Samples);
    }

    [Theory]
    [InlineData("--samples", "5")]
    [InlineData("--dataset", "=Host=a")]
    [InlineData("--dataset", "1k=")]
    [InlineData("--dataset", "1k=Host=a", "--dataset", "1K=Host=b")]
    [InlineData("--dataset", "1k=Host=a", "--samples", "0")]
    public void Rejects_invalid_input(params string[] args) =>
        Assert.Throws<ArgumentException>(() => BenchmarkArguments.Parse(args));
}
