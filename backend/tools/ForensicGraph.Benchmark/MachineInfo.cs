using System.Diagnostics;
using System.Runtime.InteropServices;
using Npgsql;

namespace ForensicGraph.Benchmark;

/// <summary>The machine and the PostgreSQL server the numbers were measured on, for the report header.</summary>
public sealed record MachineInfo(
    string Cpu,
    int LogicalCores,
    long MemoryBytes,
    string Os,
    string Runtime,
    string Build,
    string PostgresVersion,
    string SharedBuffers,
    string WorkMem,
    string Jit)
{
    public static async Task<MachineInfo> CollectAsync(string connection, CancellationToken cancellationToken)
    {
        await using var db = new NpgsqlConnection(connection);
        await db.OpenAsync(cancellationToken);
        return new MachineInfo(
            Cpu: await CpuAsync(cancellationToken),
            LogicalCores: Environment.ProcessorCount,
            MemoryBytes: GC.GetGCMemoryInfo().TotalAvailableMemoryBytes,
            Os: (OperatingSystem.IsMacOS() ? $"macOS {Environment.OSVersion.Version}" : RuntimeInformation.OSDescription)
                + $", {RuntimeInformation.OSArchitecture}",
            Runtime: RuntimeInformation.FrameworkDescription,
            Build: IsReleaseBuild ? "Release" : "Debug",
            PostgresVersion: await Postgres.ScalarAsync<string>(db, "SELECT version()", cancellationToken),
            SharedBuffers: await Postgres.ScalarAsync<string>(db, "SHOW shared_buffers", cancellationToken),
            WorkMem: await Postgres.ScalarAsync<string>(db, "SHOW work_mem", cancellationToken),
            Jit: await Postgres.ScalarAsync<string>(db, "SHOW jit", cancellationToken));
    }

    public static bool IsReleaseBuild =>
#if DEBUG
        false;
#else
        true;
#endif

    private static async Task<string> CpuAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (OperatingSystem.IsMacOS())
            {
                using var sysctl = Process.Start(new ProcessStartInfo("sysctl", "-n machdep.cpu.brand_string")
                {
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                });
                if (sysctl is not null)
                {
                    var name = (await sysctl.StandardOutput.ReadToEndAsync(cancellationToken)).Trim();
                    await sysctl.WaitForExitAsync(cancellationToken);
                    return name.Length > 0 ? name : RuntimeInformation.ProcessArchitecture.ToString();
                }
            }
            else if (OperatingSystem.IsLinux())
            {
                var line = (await File.ReadAllLinesAsync("/proc/cpuinfo", cancellationToken))
                    .FirstOrDefault(l => l.StartsWith("model name", StringComparison.Ordinal));
                if (line is not null)
                {
                    return line[(line.IndexOf(':', StringComparison.Ordinal) + 1)..].Trim();
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            // Fall through to the architecture; the CPU name is only informative.
        }

        return RuntimeInformation.ProcessArchitecture.ToString();
    }
}

/// <summary>Size of one measured database.</summary>
public sealed record DatasetInfo(long Events, long Persons, long Locations, long GraphEdges, long SizeBytes)
{
    public static async Task<DatasetInfo> ReadAsync(string connection, CancellationToken cancellationToken)
    {
        await using var db = new NpgsqlConnection(connection);
        await db.OpenAsync(cancellationToken);
        return new DatasetInfo(
            Events: await Postgres.ScalarAsync<long>(db, "SELECT count(*) FROM crime_events", cancellationToken),
            Persons: await Postgres.ScalarAsync<long>(db, "SELECT count(*) FROM persons", cancellationToken),
            Locations: await Postgres.ScalarAsync<long>(db, "SELECT count(*) FROM locations", cancellationToken),
            GraphEdges: await Postgres.ScalarAsync<long>(db, "SELECT count(*) FROM graph_edges", cancellationToken),
            SizeBytes: await Postgres.ScalarAsync<long>(
                db, "SELECT pg_database_size(current_database())", cancellationToken));
    }
}
