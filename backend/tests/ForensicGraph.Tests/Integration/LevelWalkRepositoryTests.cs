using ForensicGraph.Application.Graph;
using ForensicGraph.Benchmark;
using ForensicGraph.DataGenerator;
using ForensicGraph.Infrastructure.Graph;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ForensicGraph.Tests.Integration;

/// <summary>
/// The benchmark compares the two walks, which is fair only if they return the same thing:
/// the level walk must give the CTE's rows in the CTE's order, also where the limit cuts a level.
/// </summary>
public sealed class LevelWalkRepositoryTests
{
    [SkippableFact]
    public async Task Returns_the_same_walk_as_the_recursive_cte()
    {
        Skip.IfNot(SecurityApiFactory.IsConfigured, "FG_TEST_POSTGRES not set");
        var database = $"fg_test_walk_{Guid.NewGuid():N}";
        var connection = new NpgsqlConnectionStringBuilder(SecurityApiFactory.ServerConnectionString)
        {
            Database = database,
        }.ConnectionString;
        var dataset = DatasetGenerator.Generate(300, seed: 5);

        try
        {
            await using var db = DatasetWriter.CreateContext(connection);
            await db.Database.MigrateAsync();
            await DatasetWriter.WriteAsync(db, dataset, wipe: false, CancellationToken.None);

            var cte = new GraphRepository(db);
            var levels = new LevelWalkRepository(cte);
            var starts = dataset.Events.Take(10).Select(e => GraphNodeRef.Event(e.Id))
                .Concat(dataset.Persons.Take(10).Select(p => GraphNodeRef.Person(p.Id)))
                .Concat(dataset.Locations.Take(10).Select(l => GraphNodeRef.Location(l.Id)));
            var cut = 0;
            foreach (var start in starts)
            {
                for (var depth = 1; depth <= 3; depth++)
                {
                    foreach (var take in new[] { 20, 151 })
                    {
                        var expected = await cte.WalkAsync(start, depth, take, CancellationToken.None);
                        var actual = await levels.WalkAsync(start, depth, take, CancellationToken.None);

                        Assert.Equal(expected, actual);
                        cut += expected.Count == take ? 1 : 0;
                    }
                }
            }

            Assert.True(cut > 0, "No walk reached its limit, so the cut inside a level was not compared.");
        }
        finally
        {
            await DropAsync(database);
        }
    }

    private static async Task DropAsync(string database)
    {
        NpgsqlConnection.ClearAllPools();
        var maintenance = new NpgsqlConnectionStringBuilder(SecurityApiFactory.ServerConnectionString) { Database = "postgres" };
        await using var conn = new NpgsqlConnection(maintenance.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{database}\" WITH (FORCE)", conn);
        await cmd.ExecuteNonQueryAsync();
    }
}
