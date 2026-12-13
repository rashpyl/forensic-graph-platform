using ForensicGraph.Application.Graph;
using Npgsql;

namespace ForensicGraph.Benchmark;

/// <summary>Small helpers for the queries the benchmark sends without EF Core.</summary>
internal static class Postgres
{
    public static async Task<T> ScalarAsync<T>(NpgsqlConnection db, string sql, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, db);
        return (T)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    /// <summary>
    /// The <paramref name="perType"/> nodes of each type with the most distinct neighbours,
    /// ties broken by id.
    /// </summary>
    public static async Task<IReadOnlyList<GraphNodeRef>> HubsAsync(
        string connection, int perType, CancellationToken cancellationToken)
    {
        await using var db = new NpgsqlConnection(connection);
        await db.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand("""
            SELECT src_type, src_id
            FROM (
                SELECT src_type, src_id,
                       row_number() OVER (PARTITION BY src_type ORDER BY count(DISTINCT dst_id) DESC, src_id) AS rank
                FROM graph_edges
                WHERE dst_id IS NOT NULL
                GROUP BY src_type, src_id
            ) ranked
            WHERE rank <= @perType
            ORDER BY src_type, rank
            """, db);
        command.Parameters.AddWithValue("perType", perType);

        var hubs = new List<GraphNodeRef>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            hubs.Add(new GraphNodeRef(reader.GetString(0), reader.GetGuid(1)));
        }

        return hubs;
    }

    /// <summary>
    /// <c>EXPLAIN (ANALYZE, BUFFERS)</c> of a captured command: the query really runs, so
    /// the plan shows actual row counts, times and which indexes were read.
    /// </summary>
    public static async Task<string> ExplainAsync(
        string connection, CapturedCommand captured, CancellationToken cancellationToken)
    {
        await using var db = new NpgsqlConnection(connection);
        await db.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand("EXPLAIN (ANALYZE, BUFFERS) " + captured.Sql, db);
        command.Parameters.AddRange(captured.Parameters.Select(p => p.Clone()).ToArray());

        var lines = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            lines.Add(reader.GetString(0));
        }

        return string.Join('\n', lines);
    }
}
