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
    public void Rejects_invalid_input(params string[] args) =>
        Assert.Throws<ArgumentException>(() => GeneratorArguments.Parse(args));
}
