using System.Diagnostics;
using ForensicGraph.Application.Common;
using ForensicGraph.Application.Graph;
using ForensicGraph.Infrastructure.Graph;
using ForensicGraph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ForensicGraph.Benchmark;

/// <summary>
/// The whole run: for every dataset choose the start nodes, warm up, time the neighbourhood
/// with both walks and the path search through <see cref="GraphService"/> (no HTTP), take the
/// plans on the last dataset and write the report. Returns the process exit code.
/// </summary>
public static class BenchmarkRunner
{
    public const int Success = 0;
    public const int InvalidArguments = 2;

    /// <summary>The default node limit of the neighbourhood endpoint.</summary>
    public const int Limit = 150;

    /// <summary>The default maximum depth of the path endpoint.</summary>
    public const int PathMaxDepth = 4;

    /// <summary>Hubs per node type in the <see cref="StartSets.Hubs"/> set.</summary>
    public const int HubsPerType = 10;

    /// <summary>How many nodes around a start node the connected path targets are chosen from.</summary>
    private const int ConnectedCandidates = 1000;

    public static readonly IReadOnlyList<string> NodeTypes =
        [GraphNodeTypes.Event, GraphNodeTypes.Person, GraphNodeTypes.Location];

    public static async Task<int> RunAsync(
        IReadOnlyList<string> args,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken)
    {
        BenchmarkArguments? options;
        try
        {
            options = BenchmarkArguments.Parse(args);
        }
        catch (ArgumentException ex)
        {
            await error.WriteLineAsync(ex.Message);
            await error.WriteLineAsync(BenchmarkArguments.Usage);
            return InvalidArguments;
        }

        if (options is null)
        {
            await output.WriteLineAsync(BenchmarkArguments.Usage);
            return Success;
        }

        if (!MachineInfo.IsReleaseBuild)
        {
            await error.WriteLineAsync("Warning: Debug build, run with -c Release for numbers worth reporting.");
        }

        var startedAt = DateTime.Now;
        var results = new List<DatasetResult>();
        foreach (var dataset in options.Datasets)
        {
            await output.WriteLineAsync($"== {dataset.Name}");
            var explain = dataset == options.Datasets[^1];
            results.Add(await MeasureAsync(dataset, options, explain, output, cancellationToken));
        }

        var machine = await MachineInfo.CollectAsync(options.Datasets[^1].Connection, cancellationToken);
        var files = await ReportWriter.WriteAsync(options, startedAt, machine, results, cancellationToken);
        foreach (var file in files)
        {
            await output.WriteLineAsync($"Written {Path.GetFullPath(file)}");
        }

        return Success;
    }

    private static async Task<DatasetResult> MeasureAsync(
        BenchmarkDataset dataset,
        BenchmarkArguments options,
        bool explain,
        TextWriter output,
        CancellationToken cancellationToken)
    {
        var info = await DatasetInfo.ReadAsync(dataset.Connection, cancellationToken);
        var capture = new SqlCapture();
        await using var db = CreateContext(dataset.Connection, capture);
        var repository = new GraphRepository(db);
        var cte = new TimedRepository(repository);
        var levels = new TimedRepository(new LevelWalkRepository(repository));
        var cteService = new GraphService(cte);
        var levelsService = new GraphService(levels);

        var random = new Random(options.Seed);
        var starts = new Dictionary<string, IReadOnlyList<GraphNodeRef>>();
        foreach (var type in NodeTypes)
        {
            starts[type] = await SampleAsync(db, type, options.Samples, random, cancellationToken);
        }

        var pool = starts.Values.SelectMany(s => s).ToList();
        var hubs = await Postgres.HubsAsync(dataset.Connection, HubsPerType, cancellationToken);
        var pairs = Enumerable.Range(0, options.Samples).Select(_ => RandomPair(pool, random)).ToList();
        var connectedPairs = await ConnectedPairsAsync(repository, pairs.Select(p => p.From), random, cancellationToken);

        for (var i = 0; i < options.Warmup; i++)
        {
            var start = pool[i % pool.Count];
            await NeighborhoodAsync(cteService, cte, StartSets.Random, WalkImplementations.Cte, start, 2, cancellationToken);
            await NeighborhoodAsync(levelsService, levels, StartSets.Random, WalkImplementations.Levels, start, 2, cancellationToken);
            await PathAsync(cteService, PathPairKinds.Random, pairs[i % pairs.Count], cancellationToken);
        }

        var neighborhoods = new List<NeighborhoodSample>();
        foreach (var (set, nodes) in new[] { (StartSets.Random, pool), (StartSets.Hubs, hubs) })
        {
            for (var depth = GraphNeighborhoodQuery.MinDepth; depth <= GraphNeighborhoodQuery.MaxDepth; depth++)
            {
                for (var i = 0; i < nodes.Count; i++)
                {
                    // Alternate which walk goes first, so neither always meets the cache the other warmed.
                    NeighborhoodSample a, b;
                    if (i % 2 == 0)
                    {
                        a = await NeighborhoodAsync(cteService, cte, set, WalkImplementations.Cte, nodes[i], depth, cancellationToken);
                        b = await NeighborhoodAsync(levelsService, levels, set, WalkImplementations.Levels, nodes[i], depth, cancellationToken);
                    }
                    else
                    {
                        b = await NeighborhoodAsync(levelsService, levels, set, WalkImplementations.Levels, nodes[i], depth, cancellationToken);
                        a = await NeighborhoodAsync(cteService, cte, set, WalkImplementations.Cte, nodes[i], depth, cancellationToken);
                    }

                    var same = a.TimedOut || b.TimedOut ? (bool?)null : cte.LastWalk.SequenceEqual(levels.LastWalk);
                    neighborhoods.Add(a);
                    neighborhoods.Add(b with { SameWalk = same });
                }

                var summary = TimeSummary.Of(neighborhoods
                    .Where(s => s.Set == set && s.Depth == depth && s.Implementation == WalkImplementations.Cte && !s.TimedOut)
                    .Select(s => s.TotalMs));
                await output.WriteLineAsync(FormattableString.Invariant(
                    $"  neighbourhood ({set}) depth {depth}: p50 {summary?.P50:F1} ms, p95 {summary?.P95:F1} ms"));
            }
        }

        var paths = new List<PathSample>();
        foreach (var (kind, kindPairs) in new[] { (PathPairKinds.Random, pairs), (PathPairKinds.Connected, connectedPairs) })
        {
            foreach (var pair in kindPairs)
            {
                paths.Add(await PathAsync(cteService, kind, pair, cancellationToken));
            }

            var pathSummary = TimeSummary.Of(paths.Where(p => p.Kind == kind && !p.TimedOut).Select(p => p.TotalMs));
            await output.WriteLineAsync(FormattableString.Invariant(
                $"  path ({kind} pairs): p50 {pathSummary?.P50:F1} ms, p95 {pathSummary?.P95:F1} ms"));
        }

        var plans = explain
            ? await ExplainAsync(dataset, repository, capture, neighborhoods, cancellationToken)
            : [];
        return new DatasetResult(dataset, info, neighborhoods, paths, plans);
    }

    private static ForensicGraphDbContext CreateContext(string connection, SqlCapture capture)
    {
        var options = new DbContextOptionsBuilder<ForensicGraphDbContext>()
            .UseNpgsql(connection)
            .AddInterceptors(capture)
            .Options;
        return new ForensicGraphDbContext(options);
    }

    /// <summary>
    /// <paramref name="count"/> random ids of one node type. The ids are read in a fixed order
    /// first, so the same seed picks the same nodes on the same data.
    /// </summary>
    private static async Task<IReadOnlyList<GraphNodeRef>> SampleAsync(
        ForensicGraphDbContext db, string type, int count, Random random, CancellationToken cancellationToken)
    {
        var ids = type switch
        {
            GraphNodeTypes.Event => db.CrimeEvents.Select(e => e.Id),
            GraphNodeTypes.Person => db.Persons.Select(p => p.Id),
            _ => db.Locations.Select(l => l.Id),
        };
        var all = await ids.OrderBy(id => id).ToArrayAsync(cancellationToken);
        random.Shuffle(all);
        return all.Take(count).Select(id => new GraphNodeRef(type, id)).ToList();
    }

    /// <summary>Two different nodes; a pool of one node gives a pair of the node with itself.</summary>
    private static (GraphNodeRef From, GraphNodeRef To) RandomPair(IReadOnlyList<GraphNodeRef> pool, Random random)
    {
        var from = random.Next(pool.Count);
        var to = pool.Count == 1 ? from : (from + 1 + random.Next(pool.Count - 1)) % pool.Count;
        return (pool[from], pool[to]);
    }

    /// <summary>
    /// For each start, a random target among the nodes 2 or more edges away (1 when there are
    /// none further), found with the level walk. Starts without neighbours are skipped.
    /// </summary>
    private static async Task<IReadOnlyList<(GraphNodeRef From, GraphNodeRef To)>> ConnectedPairsAsync(
        GraphRepository repository, IEnumerable<GraphNodeRef> starts, Random random, CancellationToken cancellationToken)
    {
        var walker = new LevelWalkRepository(repository);
        var pairs = new List<(GraphNodeRef From, GraphNodeRef To)>();
        foreach (var start in starts)
        {
            var walk = await walker.WalkAsync(start, PathMaxDepth, ConnectedCandidates, cancellationToken);
            var far = walk.Where(w => w.Depth >= 2).ToList();
            var targets = far.Count > 0 ? far : walk.Where(w => w.Depth == 1).ToList();
            if (targets.Count > 0)
            {
                pairs.Add((start, targets[random.Next(targets.Count)].Node));
            }
        }

        return pairs;
    }

    private static async Task<NeighborhoodSample> NeighborhoodAsync(
        GraphService service,
        TimedRepository repository,
        string set,
        string implementation,
        GraphNodeRef start,
        int depth,
        CancellationToken cancellationToken)
    {
        var query = new GraphNeighborhoodQuery { Node = start.ToString(), Depth = depth, Limit = Limit };
        var started = Stopwatch.GetTimestamp();
        try
        {
            var graph = await service.GetNeighborhoodAsync(query, cancellationToken);
            return new NeighborhoodSample(
                set, implementation, start, depth,
                TotalMs: Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                WalkMs: repository.LastWalkTime.TotalMilliseconds,
                graph.Nodes.Count, graph.Edges.Count, graph.Truncated, TimedOut: false);
        }
        catch (QueryTimeoutException)
        {
            return new NeighborhoodSample(
                set, implementation, start, depth,
                TotalMs: Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                WalkMs: double.NaN, Nodes: 0, Edges: 0, Truncated: false, TimedOut: true);
        }
    }

    private static async Task<PathSample> PathAsync(
        GraphService service, string kind, (GraphNodeRef From, GraphNodeRef To) pair, CancellationToken cancellationToken)
    {
        var query = new GraphPathQuery { From = pair.From.ToString(), To = pair.To.ToString(), MaxDepth = PathMaxDepth };
        var started = Stopwatch.GetTimestamp();
        try
        {
            var path = await service.GetPathAsync(query, cancellationToken);
            return new PathSample(kind, pair.From, pair.To, Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                path.Found, Length: Math.Max(0, path.Nodes.Count - 1), TimedOut: false);
        }
        catch (QueryTimeoutException)
        {
            return new PathSample(kind, pair.From, pair.To, Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                Found: false, Length: 0, TimedOut: true);
        }
    }

    /// <summary>For every depth, the plan of the CTE walk from the start node with the median walk time.</summary>
    private static async Task<IReadOnlyList<ExplainedWalk>> ExplainAsync(
        BenchmarkDataset dataset,
        GraphRepository repository,
        SqlCapture capture,
        IReadOnlyList<NeighborhoodSample> neighborhoods,
        CancellationToken cancellationToken)
    {
        var plans = new List<ExplainedWalk>();
        for (var depth = GraphNeighborhoodQuery.MinDepth; depth <= GraphNeighborhoodQuery.MaxDepth; depth++)
        {
            var timed = neighborhoods
                .Where(s => s.Set == StartSets.Random && s.Depth == depth
                    && s.Implementation == WalkImplementations.Cte && !s.TimedOut)
                .OrderBy(s => s.WalkMs)
                .ToList();
            if (timed.Count == 0)
            {
                continue;
            }

            var start = timed[(timed.Count - 1) / 2].Start;
            capture.Arm();
            await repository.WalkAsync(start, depth, Limit + 1, cancellationToken);
            if (capture.Captured is { } command)
            {
                plans.Add(new ExplainedWalk(depth, start,
                    await Postgres.ExplainAsync(dataset.Connection, command, cancellationToken)));
            }
        }

        return plans;
    }
}
