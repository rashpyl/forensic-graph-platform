using ForensicGraph.DataGenerator;

namespace ForensicGraph.Tests.Tools;

public sealed class GeneratorArgumentsTests
{
    [Fact]
    public void Reads_all_options()
    {
        var options = GeneratorArguments.Parse(
            ["--connection", "Host=x", "--events", "500", "--seed", "3", "--wipe", "--truth", "out.json", "--no-officers"]);

        Assert.Equal(new GeneratorArguments("Host=x", 500, 3, true, "out.json", false), options);
    }

    [Fact]
    public void Uses_defaults()
    {
        var options = GeneratorArguments.Parse(["--events", "10", "--connection", "Host=x"]);

        Assert.Equal(
            new GeneratorArguments("Host=x", 10, GeneratorArguments.DefaultSeed, false, "data/synthetic/ground_truth-10-seed42.json", true),
            options);
    }

    [Fact]
    public void Default_truth_file_names_the_dataset()
    {
        var options = GeneratorArguments.Parse(["--events", "500", "--seed", "7", "--no-officers", "--connection", "Host=x"]);

        Assert.Equal("data/synthetic/ground_truth-500-seed7-no-officers.json", options!.TruthPath);
    }

    [Fact]
    public void Reads_the_recorded_share_and_names_its_truth_file()
    {
        var options = GeneratorArguments.Parse(["--events", "500", "--recorded-share", "0.3", "--connection", "Host=x"]);

        Assert.Equal(0.3, options!.RecordedShare);
        Assert.Equal("data/synthetic/ground_truth-500-seed42-recorded0.3.json", options.TruthPath);
    }

    [Fact]
    public void Reads_event_chain_options_and_names_their_truth_files()
    {
        var chains = GeneratorArguments.Parse(["--events", "500", "--event-chains", "--connection", "Host=x"]);
        var linked = GeneratorArguments.Parse(
            ["--events", "500", "--event-chains", "--event-link-recorded-share", "0.3", "--connection", "Host=x"]);

        Assert.Equal(new EventChainOptions(0.5), chains!.Chains);
        Assert.Equal("data/synthetic/ground_truth-500-seed42-chains.json", chains.TruthPath);
        Assert.Equal(new EventChainOptions(0.3), linked!.Chains);
        Assert.Equal("data/synthetic/ground_truth-500-seed42-chains-linked0.3.json", linked.TruthPath);
        Assert.Null(GeneratorArguments.Parse(["--events", "500", "--connection", "Host=x"])!.Chains);
    }

    [Fact]
    public void Reads_if_empty()
    {
        Assert.True(GeneratorArguments.Parse(["--connection", "Host=x", "--events", "500", "--if-empty"])!.IfEmpty);
        Assert.False(GeneratorArguments.Parse(["--connection", "Host=x", "--events", "500"])!.IfEmpty);
    }

    [Fact]
    public void Help_returns_null() => Assert.Null(GeneratorArguments.Parse(["--help"]));

    [Theory]
    [InlineData("--events", "100")]
    [InlineData("--connection", "Host=x")]
    [InlineData("--connection", "Host=x", "--events", "9")]
    [InlineData("--connection", "Host=x", "--events", "100", "--recorded-share", "1.5")]
    [InlineData("--connection", "Host=x", "--events", "100", "--recorded-share", "half")]
    [InlineData("--connection", "Host=x", "--events", "1000001")]
    [InlineData("--connection", "Host=x", "--events", "many")]
    [InlineData("--connection", "Host=x", "--events", "100", "--seed", "-1")]
    [InlineData("--connection", "Host=x", "--events", "100", "--fast")]
    [InlineData("--connection", "--events", "100")]
    [InlineData("--connection", "Host=x", "--events", "100", "--event-link-recorded-share", "0.3")]
    [InlineData("--connection", "Host=x", "--events", "100", "--event-chains", "--event-link-recorded-share", "2")]
    [InlineData("--connection", "Host=x", "--events", "100", "--wipe", "--if-empty")]
    public void Rejects_invalid_input(params string[] args) =>
        Assert.Throws<ArgumentException>(() => GeneratorArguments.Parse(args));
}
