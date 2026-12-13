using System.Globalization;

namespace ForensicGraph.Benchmark;

/// <summary>A database to measure: a short name for the report and its connection string.</summary>
public sealed record BenchmarkDataset(string Name, string Connection);

/// <summary>
/// Command-line options of the benchmark. <see cref="Parse"/> throws
/// <see cref="ArgumentException"/> with a readable message on invalid input.
/// </summary>
public sealed record BenchmarkArguments(
    IReadOnlyList<BenchmarkDataset> Datasets,
    int Samples,
    int Seed,
    int Warmup,
    string OutputDirectory)
{
    public const int DefaultSamples = 100;
    public const int DefaultSeed = 42;
    public const int DefaultWarmup = 10;
    public const string DefaultOutputDirectory = "docs/benchmarks";

    public const string Usage = """
        Usage: dotnet run -c Release --project backend/tools/ForensicGraph.Benchmark -- [options]

          --dataset <name>=<connection>  database to measure, repeatable (at least one);
                                         EXPLAIN plans are taken from the last one
          --samples <n>                  start nodes per node type and node pairs for the path, default 100
          --seed <n>                     random seed for choosing the nodes, default 42
          --warmup <n>                   unrecorded runs before measuring, default 10
          --out <dir>                    report directory, default docs/benchmarks
          --help                         show this text
        """;

    /// <summary>The parsed options, or <c>null</c> when <c>--help</c> was asked for.</summary>
    public static BenchmarkArguments? Parse(IReadOnlyList<string> args)
    {
        var datasets = new List<BenchmarkDataset>();
        var samples = DefaultSamples;
        var seed = DefaultSeed;
        var warmup = DefaultWarmup;
        var output = DefaultOutputDirectory;

        for (var i = 0; i < args.Count; i++)
        {
            switch (args[i])
            {
                case "--help" or "-h":
                    return null;
                case "--dataset":
                    datasets.Add(Dataset(Value(args, ref i)));
                    break;
                case "--samples":
                    samples = Number(args, ref i);
                    break;
                case "--seed":
                    seed = Number(args, ref i);
                    break;
                case "--warmup":
                    warmup = Number(args, ref i);
                    break;
                case "--out":
                    output = Value(args, ref i);
                    break;
                default:
                    throw new ArgumentException($"Unknown option '{args[i]}'.");
            }
        }

        if (datasets.Count == 0)
        {
            throw new ArgumentException("At least one --dataset is required.");
        }

        if (datasets.Select(d => d.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != datasets.Count)
        {
            throw new ArgumentException("Dataset names must be unique.");
        }

        if (samples is < 1 or > 10_000)
        {
            throw new ArgumentException("--samples must be between 1 and 10000.");
        }

        if (warmup is < 0 or > 1_000)
        {
            throw new ArgumentException("--warmup must be between 0 and 1000.");
        }

        return new BenchmarkArguments(datasets, samples, seed, warmup, output);
    }

    private static BenchmarkDataset Dataset(string value)
    {
        var separator = value.IndexOf('=', StringComparison.Ordinal);
        if (separator <= 0 || separator == value.Length - 1)
        {
            throw new ArgumentException($"--dataset must look like 'name=connection string', got '{value}'.");
        }

        return new BenchmarkDataset(value[..separator].Trim(), value[(separator + 1)..]);
    }

    private static string Value(IReadOnlyList<string> args, ref int i)
    {
        if (i + 1 >= args.Count || args[i + 1].StartsWith("--", StringComparison.Ordinal))
        {
            throw new ArgumentException($"{args[i]} needs a value.");
        }

        return args[++i];
    }

    private static int Number(IReadOnlyList<string> args, ref int i)
    {
        var name = args[i];
        var value = Value(args, ref i);
        return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
            ? number
            : throw new ArgumentException($"{name} must be a whole number, got '{value}'.");
    }
}
