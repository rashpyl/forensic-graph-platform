using ForensicGraph.DataGenerator;
using Npgsql;

namespace ForensicGraph.Tests.Integration;

/// <summary>The generator end to end against a throw-away PostgreSQL database.</summary>
public sealed class DataGeneratorDatabaseTests
{
    /// <summary>More than one 1000-row chunk, so every table also gets a partial last chunk.</summary>
    private const int EventCount = 1500;
    private const int Seed = 3;

    [SkippableFact]
    public async Task Writes_the_dataset_without_audit_and_refuses_a_non_empty_database_without_wipe()
    {
        Skip.IfNot(SecurityApiFactory.IsConfigured, "FG_TEST_POSTGRES not set");
        var database = $"fg_test_gen_{Guid.NewGuid():N}";
        var connection = new NpgsqlConnectionStringBuilder(SecurityApiFactory.ServerConnectionString)
        {
            Database = database,
        }.ConnectionString;
        var truthPath = Path.Combine(Path.GetTempPath(), $"{database}.json");
        string[] args = ["--connection", connection, "--events", $"{EventCount}", "--seed", $"{Seed}", "--truth", truthPath];
        var expected = DatasetGenerator.Generate(EventCount, Seed);

        try
        {
            Assert.Equal(GeneratorRunner.Success, await RunAsync(args));
            await AssertStoredAsync(connection, expected);
            Assert.Equal(expected.Truth.ToJson(), await File.ReadAllTextAsync(truthPath));

            Assert.Equal(GeneratorRunner.DatabaseNotEmpty, await RunAsync(args));
            Assert.Equal(GeneratorRunner.Success, await RunAsync([.. args, "--if-empty", "--seed", "4"]));
            await AssertStoredAsync(connection, expected); // unchanged: seed 4 was not written

            Assert.Equal(GeneratorRunner.Success, await RunAsync([.. args, "--wipe"]));
            await AssertStoredAsync(connection, expected);
        }
        finally
        {
            File.Delete(truthPath);
            await DropAsync(database);
        }
    }

    /// <summary>
    /// Every generated row is in the database, nothing was audited, and <c>graph_edges</c>
    /// has both directions of every relation. It is counted the way its readers see it:
    /// distinct rows without NULL ids.
    /// </summary>
    private static async Task AssertStoredAsync(string connection, SyntheticDataset dataset)
    {
        Assert.Equal(dataset.Persons.Count, await CountAsync(connection, "persons"));
        Assert.Equal(dataset.Events.Count, await CountAsync(connection, "crime_events"));
        Assert.Equal(dataset.Participants.Count, await CountAsync(connection, "event_persons"));
        Assert.Equal(dataset.Links.Count, await CountAsync(connection, "event_links"));
        Assert.Equal(dataset.Associations.Count, await CountAsync(connection, "person_associations"));
        Assert.Equal(dataset.Locations.Count, await CountAsync(connection, "locations"));
        Assert.Equal(0, await CountAsync(connection, "audit_entries"));

        var relations = dataset.Participants.Select(p => (p.CrimeEventId, p.PersonId)).Distinct().Count()
            + dataset.Links.Count
            + dataset.Events.Count(e => e.LocationId is not null)
            + dataset.Associations.Count;
        Assert.Equal(2 * relations, await CountAsync(connection, """
            (SELECT DISTINCT src_type, src_id, dst_type, dst_id, edge_type
             FROM graph_edges
             WHERE src_id IS NOT NULL AND dst_id IS NOT NULL) AS edges
            """));
    }

    private static Task<int> RunAsync(string[] args) =>
        GeneratorRunner.RunAsync(args, TextWriter.Null, TextWriter.Null, CancellationToken.None);

    private static async Task<long> CountAsync(string connectionString, string from)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand($"SELECT count(*) FROM {from}", conn);
        return (long)(await cmd.ExecuteScalarAsync())!;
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
