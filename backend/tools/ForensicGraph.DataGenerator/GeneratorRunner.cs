using System.Diagnostics;
using Microsoft.EntityFrameworkCore;

namespace ForensicGraph.DataGenerator;

/// <summary>
/// The whole run: parse the options, migrate the database, generate the dataset,
/// write it and the ground truth. Returns the process exit code.
/// </summary>
public static class GeneratorRunner
{
    public const int Success = 0;
    public const int DatabaseNotEmpty = 1;
    public const int InvalidArguments = 2;

    public static async Task<int> RunAsync(
        IReadOnlyList<string> args,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken)
    {
        GeneratorArguments? options;
        try
        {
            options = GeneratorArguments.Parse(args);
        }
        catch (ArgumentException ex)
        {
            await error.WriteLineAsync(ex.Message);
            await error.WriteLineAsync(GeneratorArguments.Usage);
            return InvalidArguments;
        }

        if (options is null)
        {
            await output.WriteLineAsync(GeneratorArguments.Usage);
            return Success;
        }

        await using var db = DatasetWriter.CreateContext(options.Connection);
        await db.Database.MigrateAsync(cancellationToken);
        if (!options.Wipe && await DatasetWriter.HasDataAsync(db, cancellationToken))
        {
            if (options.IfEmpty)
            {
                await output.WriteLineAsync("The database already contains data; nothing was written (--if-empty).");
                return Success;
            }

            await error.WriteLineAsync("The database already contains events, persons or locations. Use --wipe to replace them.");
            return DatabaseNotEmpty;
        }

        var stopwatch = Stopwatch.StartNew();
        var dataset = DatasetGenerator.Generate(
            options.Events, options.Seed, options.Officers, options.RecordedShare, options.Chains);
        var generated = stopwatch.Elapsed;
        await DatasetWriter.WriteAsync(db, dataset, options.Wipe, cancellationToken);
        var written = stopwatch.Elapsed - generated;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(options.TruthPath))!);
        await File.WriteAllTextAsync(options.TruthPath, dataset.Truth.ToJson(), cancellationToken);

        var truth = dataset.Truth;
        await output.WriteLineAsync(FormattableString.Invariant(
            $"Generated in {generated.TotalSeconds:F1} s, written in {written.TotalSeconds:F1} s."));
        await output.WriteLineAsync(
            $"{dataset.Events.Count} events, {dataset.Locations.Count} locations, {dataset.Persons.Count} persons, "
            + $"{dataset.Participants.Count} participants, {dataset.Links.Count} links, "
            + $"{dataset.Associations.Count} associations.");
        await output.WriteLineAsync(
            $"Ground truth: {truth.Crews.Count} crews, {truth.Series.Count} series, "
            + $"{truth.HiddenAssociations.Count} hidden and {truth.NoiseAssociations.Count} noise associations, "
            + $"{truth.Officers.Count} officers -> {Path.GetFullPath(options.TruthPath)}");
        if (truth.EventChains is { } chains)
        {
            var links = chains.SelectMany(c => c.Links).ToList();
            await output.WriteLineAsync(
                $"Event chains: {chains.Count} ({string.Join(", ", chains.GroupBy(c => c.Scenario).Select(g => $"{g.Key} {g.Count()}"))}), "
                + $"{links.Count(l => l.Recorded)} of {links.Count} links recorded, {truth.Decoys!.Sum(d => d.Events.Count)} decoy events.");
        }
        return Success;
    }
}
