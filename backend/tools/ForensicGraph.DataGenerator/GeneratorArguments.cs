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
    bool Officers,
    double RecordedShare = DatasetGenerator.DefaultRecordedShare,
    EventChainOptions? Chains = null,
    bool IfEmpty = false)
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
          --wipe                 delete existing events, persons, locations, links, associations, suggestions and dismissals first
          --if-empty             write only into a database without events, persons and locations;
                                 otherwise do nothing and exit with 0 (for start-up scripts)
          --truth <path>         where to write the ground truth, default
                                 data/synthetic/ground_truth-<events>-seed<seed>.json
          --no-officers          leave police officers out of the events
          --recorded-share <x>   share of crew associations that are recorded, 0 to 1,
                                 default 0.7; only for sensitivity experiments
          --event-chains         add event chains for event-link prediction (getaway
                                 car, courier, stalking, stolen goods, skimming) and
                                 decoys, on top of --events
          --event-link-recorded-share <x>
                                 share of chain links that are recorded, 0 to 1,
                                 default 0.5; needs --event-chains
          --help                 show this text
        """;

    /// <summary>The parsed options, or <c>null</c> when <c>--help</c> was asked for.</summary>
    public static GeneratorArguments? Parse(IReadOnlyList<string> args)
    {
        string? connection = null;
        int? events = null;
        var seed = DefaultSeed;
        var wipe = false;
        var ifEmpty = false;
        string? truthPath = null;
        var officers = true;
        var recordedShare = DatasetGenerator.DefaultRecordedShare;
        var chains = false;
        double? linkShare = null;

        for (var i = 0; i < args.Count; i++)
        {
            switch (args[i])
            {
                case "--help" or "-h":
                    return null;
                case "--wipe":
                    wipe = true;
                    break;
                case "--if-empty":
                    ifEmpty = true;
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
                case "--recorded-share":
                    recordedShare = Share(args, ref i);
                    break;
                case "--event-chains":
                    chains = true;
                    break;
                case "--event-link-recorded-share":
                    linkShare = Share(args, ref i);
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

        if (wipe && ifEmpty)
        {
            throw new ArgumentException("--wipe and --if-empty cannot be used together.");
        }

        if (linkShare is not null && !chains)
        {
            throw new ArgumentException("--event-link-recorded-share needs --event-chains.");
        }

        var chainOptions = chains
            ? new EventChainOptions(linkShare ?? EventChainOptions.DefaultLinkRecordedShare)
            : null;
        return new GeneratorArguments(
            connection,
            count,
            seed,
            wipe,
            truthPath ?? DefaultTruthPath(count, seed, officers, recordedShare, chainOptions),
            officers,
            recordedShare,
            chainOptions,
            ifEmpty);
    }

    /// <summary>One file per dataset, so generating another size does not overwrite it.</summary>
    public static string DefaultTruthPath(
        int events,
        int seed,
        bool officers,
        double recordedShare = DatasetGenerator.DefaultRecordedShare,
        EventChainOptions? chains = null)
    {
        var share = recordedShare == DatasetGenerator.DefaultRecordedShare
            ? ""
            : "-recorded" + recordedShare.ToString("0.##", CultureInfo.InvariantCulture);
        var chainPart = chains switch
        {
            null => "",
            { LinkRecordedShare: EventChainOptions.DefaultLinkRecordedShare } => "-chains",
            _ => "-chains-linked" + chains.LinkRecordedShare.ToString("0.##", CultureInfo.InvariantCulture),
        };
        return $"{DefaultTruthDirectory}/ground_truth-{events}-seed{seed}{(officers ? "" : "-no-officers")}{share}{chainPart}.json";
    }

    private static string Value(IReadOnlyList<string> args, ref int i)
    {
        if (i + 1 >= args.Count || args[i + 1].StartsWith("--", StringComparison.Ordinal))
        {
            throw new ArgumentException($"{args[i]} needs a value.");
        }

        i++;
        return args[i];
    }

    private static double Share(IReadOnlyList<string> args, ref int i)
    {
        var option = args[i];
        var text = Value(args, ref i);
        return double.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var share)
            && share is >= 0 and <= 1
            ? share
            : throw new ArgumentException($"{option} must be a number from 0 to 1, e.g. 0.5.");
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
