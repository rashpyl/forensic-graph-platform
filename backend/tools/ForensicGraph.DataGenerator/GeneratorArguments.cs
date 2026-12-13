using System.Globalization;

namespace ForensicGraph.DataGenerator;

/// <summary>
/// Command-line options of the generator. <see cref="Parse"/> throws
/// <see cref="ArgumentException"/> with a readable message on invalid input.
/// </summary>
public sealed record GeneratorArguments(
    string Connection,
    int Events,
    int Seed,
    bool Wipe,
    string TruthPath,
    bool Officers)
{
    public const int MinEvents = 10;
    public const int MaxEvents = 1_000_000;
    public const int DefaultSeed = 42;
    /// <summary>Ground truth files go here unless <c>--truth</c> says otherwise; ignored by git.</summary>
    public const string DefaultTruthDirectory = "data/synthetic";

    public const string Usage = """
        Usage: dotnet run --project backend/tools/ForensicGraph.DataGenerator -- [options]

          --connection <string>  PostgreSQL connection string (required)
          --events <n>           number of crime events, 10 to 1000000 (required)
          --seed <n>             random seed, default 42
          --wipe                 delete existing events, persons, locations, links and associations first
          --truth <path>         where to write the ground truth, default
                                 data/synthetic/ground_truth-<events>-seed<seed>.json
          --no-officers          leave police officers out of the events
          --help                 show this text
        """;

    /// <summary>The parsed options, or <c>null</c> when <c>--help</c> was asked for.</summary>
    public static GeneratorArguments? Parse(IReadOnlyList<string> args)
    {
        string? connection = null;
        int? events = null;
        var seed = DefaultSeed;
        var wipe = false;
        string? truthPath = null;
        var officers = true;

        for (var i = 0; i < args.Count; i++)
        {
            switch (args[i])
            {
                case "--help" or "-h":
                    return null;
                case "--wipe":
                    wipe = true;
                    break;
                case "--no-officers":
                    officers = false;
                    break;
                case "--connection":
                    connection = Value(args, ref i);
                    break;
                case "--events":
                    events = Number(args, ref i);
                    break;
                case "--seed":
                    seed = Number(args, ref i);
                    break;
                case "--truth":
                    truthPath = Value(args, ref i);
                    break;
                default:
                    throw new ArgumentException($"Unknown option '{args[i]}'.");
            }
        }

        if (string.IsNullOrWhiteSpace(connection))
        {
            throw new ArgumentException("--connection is required.");
        }

        if (events is not { } count)
        {
            throw new ArgumentException("--events is required.");
        }

        if (count is < MinEvents or > MaxEvents)
        {
            throw new ArgumentException($"--events must be between {MinEvents} and {MaxEvents}.");
        }

        return new GeneratorArguments(
            connection, count, seed, wipe, truthPath ?? DefaultTruthPath(count, seed, officers), officers);
    }

    /// <summary>One file per dataset, so generating another size does not overwrite it.</summary>
    public static string DefaultTruthPath(int events, int seed, bool officers) =>
        $"{DefaultTruthDirectory}/ground_truth-{events}-seed{seed}{(officers ? "" : "-no-officers")}.json";

    private static string Value(IReadOnlyList<string> args, ref int i)
    {
        if (i + 1 >= args.Count || args[i + 1].StartsWith("--", StringComparison.Ordinal))
        {
            throw new ArgumentException($"{args[i]} needs a value.");
        }

        i++;
        return args[i];
    }

    private static int Number(IReadOnlyList<string> args, ref int i)
    {
        var option = args[i];
        var text = Value(args, ref i);
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? number
            : throw new ArgumentException($"{option} must be a non-negative whole number.");
    }
}
