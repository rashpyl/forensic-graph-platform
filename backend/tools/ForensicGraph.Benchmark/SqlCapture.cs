using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace ForensicGraph.Benchmark;

/// <summary>The text and parameters of a command EF Core sent to the database.</summary>
public sealed record CapturedCommand(string Sql, IReadOnlyList<NpgsqlParameter> Parameters);

/// <summary>
/// Remembers the next recursive walk query after <see cref="Arm"/>, so its plan can be shown
/// with <c>EXPLAIN</c> exactly as the application sends it.
/// </summary>
public sealed class SqlCapture : DbCommandInterceptor
{
    private bool _armed;

    public CapturedCommand? Captured { get; private set; }

    public void Arm()
    {
        _armed = true;
        Captured = null;
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        if (_armed && command.CommandText.Contains("WITH RECURSIVE", StringComparison.Ordinal))
        {
            _armed = false;
            Captured = new CapturedCommand(
                command.CommandText,
                command.Parameters.Cast<NpgsqlParameter>().Select(p => p.Clone()).ToList());
        }

        return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }
}
