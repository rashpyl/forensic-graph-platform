using ForensicGraph.Domain.Persons;
using Npgsql;

namespace ForensicGraph.Tests.Integration;

/// <summary>
/// Checks that the database itself enforces the relationships between persons,
/// events and links, independently of the application code.
/// </summary>
public sealed class ReferentialIntegrityTests : IClassFixture<SecurityApiFactory>
{
    private const string ForeignKeyViolation = "23503";
    private const string CheckViolation = "23514";

    private readonly SecurityApiFactory _factory;

    public ReferentialIntegrityTests(SecurityApiFactory factory)
    {
        _factory = factory;
    }

    [SkippableFact]
    public async Task Rows_pointing_to_missing_person_or_event_are_rejected()
    {
        Skip.IfNot(SecurityApiFactory.IsConfigured, "FG_TEST_POSTGRES not set");
        await using var conn = await OpenAsync();
        var eventId = await InsertEventAsync(conn);

        var orphanAssignment = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(conn,
            "INSERT INTO event_persons (crime_event_id, person_id, role, created_at) VALUES (@e, @missing, 1, now())",
            ("e", eventId), ("missing", Guid.NewGuid())));
        var orphanLink = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(conn,
            "INSERT INTO event_links (from_event_id, to_event_id, created_at) VALUES (@e, @missing, now())",
            ("e", eventId), ("missing", Guid.NewGuid())));

        Assert.Equal(ForeignKeyViolation, orphanAssignment.SqlState);
        Assert.Equal(ForeignKeyViolation, orphanLink.SqlState);
    }

    [SkippableFact]
    public async Task Deleting_person_or_event_removes_dependent_rows()
    {
        Skip.IfNot(SecurityApiFactory.IsConfigured, "FG_TEST_POSTGRES not set");
        await using var conn = await OpenAsync();
        var from = await InsertEventAsync(conn);
        var to = await InsertEventAsync(conn);
        var personId = Guid.NewGuid();
        await ExecuteAsync(conn,
            "INSERT INTO persons (id, first_name, last_name, citizenships, passport_numbers, created_at, updated_at) " +
            "VALUES (@p, 'Test', 'Person', '{}', '{}', now(), now())",
            ("p", personId));
        await ExecuteAsync(conn,
            "INSERT INTO event_persons (crime_event_id, person_id, role, created_at) VALUES (@e, @p, 1, now())",
            ("e", from), ("p", personId));
        await ExecuteAsync(conn,
            "INSERT INTO event_links (from_event_id, to_event_id, created_at) VALUES (@f, @t, now())",
            ("f", from), ("t", to));

        await ExecuteAsync(conn, "DELETE FROM persons WHERE id = @p", ("p", personId));
        Assert.Equal(0L, await CountAsync(conn, "event_persons", "person_id", personId));

        await ExecuteAsync(conn, "DELETE FROM crime_events WHERE id = @t", ("t", to));
        Assert.Equal(0L, await CountAsync(conn, "event_links", "to_event_id", to));
    }

    [SkippableFact]
    public async Task Location_with_events_cannot_be_deleted()
    {
        Skip.IfNot(SecurityApiFactory.IsConfigured, "FG_TEST_POSTGRES not set");
        await using var conn = await OpenAsync();
        var locationId = Guid.NewGuid();
        await ExecuteAsync(conn,
            "INSERT INTO locations (id, latitude, longitude, created_at) VALUES (@l, 50, 14, now())",
            ("l", locationId));
        var eventId = await InsertEventAsync(conn);
        await ExecuteAsync(conn,
            "UPDATE crime_events SET latitude = 50, longitude = 14, location_id = @l WHERE id = @e",
            ("l", locationId), ("e", eventId));

        var delete = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(conn,
            "DELETE FROM locations WHERE id = @l", ("l", locationId)));
        var orphan = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(conn,
            "UPDATE crime_events SET location_id = @missing WHERE id = @e",
            ("missing", Guid.NewGuid()), ("e", eventId)));

        Assert.Equal(ForeignKeyViolation, delete.SqlState);
        Assert.Equal(ForeignKeyViolation, orphan.SqlState);
    }

    [SkippableFact]
    public async Task Association_is_stored_once_per_pair_and_removed_with_a_person()
    {
        Skip.IfNot(SecurityApiFactory.IsConfigured, "FG_TEST_POSTGRES not set");
        await using var conn = await OpenAsync();
        var (a, b) = PersonAssociation.OrderPair(await InsertPersonAsync(conn), await InsertPersonAsync(conn));
        const string insert =
            "INSERT INTO person_associations (person_a_id, person_b_id, type, confidence, created_at, updated_at) " +
            "VALUES (@a, @b, 1, @c, now(), now())";

        await ExecuteAsync(conn, insert, ("a", a), ("b", b), ("c", 3));
        var reversed = await Assert.ThrowsAsync<PostgresException>(() =>
            ExecuteAsync(conn, insert, ("a", b), ("b", a), ("c", 3)));
        var self = await Assert.ThrowsAsync<PostgresException>(() =>
            ExecuteAsync(conn, insert, ("a", a), ("b", a), ("c", 3)));
        var confidence = await Assert.ThrowsAsync<PostgresException>(() =>
            ExecuteAsync(conn, "UPDATE person_associations SET confidence = 6 WHERE person_a_id = @a", ("a", a)));

        Assert.Equal(CheckViolation, reversed.SqlState);
        Assert.Equal(CheckViolation, self.SqlState);
        Assert.Equal(CheckViolation, confidence.SqlState);

        await ExecuteAsync(conn, "DELETE FROM persons WHERE id = @b", ("b", b));
        Assert.Equal(0L, await CountAsync(conn, "person_associations", "person_a_id", a));
    }

    /// <summary>
    /// The domain orders a pair with <see cref="Guid.CompareTo(Guid)"/>; the check
    /// constraint compares PostgreSQL <c>uuid</c> values. Both must agree on every pair.
    /// </summary>
    [SkippableFact]
    public async Task Guid_ordering_matches_postgres_uuid_ordering()
    {
        Skip.IfNot(SecurityApiFactory.IsConfigured, "FG_TEST_POSTGRES not set");
        await using var conn = await OpenAsync();
        var pairs = Enumerable.Range(0, 2000)
            .Select(_ => PersonAssociation.OrderPair(Guid.NewGuid(), Guid.NewGuid()))
            .ToArray();

        await using var cmd = new NpgsqlCommand(
            "SELECT bool_and(a < b) FROM unnest(@as, @bs) AS t(a, b)", conn);
        cmd.Parameters.AddWithValue("as", pairs.Select(p => p.A).ToArray());
        cmd.Parameters.AddWithValue("bs", pairs.Select(p => p.B).ToArray());

        Assert.True((bool)(await cmd.ExecuteScalarAsync())!);
    }

    private async Task<NpgsqlConnection> OpenAsync()
    {
        // Creating a client starts the host, which creates and migrates the test database.
        _factory.CreateClient().Dispose();
        var conn = new NpgsqlConnection(_factory.DatabaseConnectionString);
        await conn.OpenAsync();
        return conn;
    }

    private static async Task<Guid> InsertEventAsync(NpgsqlConnection conn)
    {
        var id = Guid.NewGuid();
        await ExecuteAsync(conn,
            "INSERT INTO crime_events (id, title, event_type, occurred_at, severity, created_at, updated_at) " +
            "VALUES (@id, 'Test event', 10, now(), 1, now(), now())",
            ("id", id));
        return id;
    }

    private static async Task<Guid> InsertPersonAsync(NpgsqlConnection conn)
    {
        var id = Guid.NewGuid();
        await ExecuteAsync(conn,
            "INSERT INTO persons (id, first_name, last_name, citizenships, passport_numbers, created_at, updated_at) " +
            "VALUES (@p, 'Test', 'Person', '{}', '{}', now(), now())",
            ("p", id));
        return id;
    }

    private static async Task ExecuteAsync(NpgsqlConnection conn, string sql, params (string Name, object Value)[] args)
    {
        await using var cmd = new NpgsqlCommand(sql, conn);
        foreach (var (name, value) in args)
        {
            cmd.Parameters.AddWithValue(name, value);
        }

        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<long> CountAsync(NpgsqlConnection conn, string table, string column, Guid value)
    {
        await using var cmd = new NpgsqlCommand($"SELECT count(*) FROM {table} WHERE {column} = @v", conn);
        cmd.Parameters.AddWithValue("v", value);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }
}
