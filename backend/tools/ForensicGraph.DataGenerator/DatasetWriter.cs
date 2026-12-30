using ForensicGraph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ForensicGraph.DataGenerator;

/// <summary>
/// Writes a <see cref="SyntheticDataset"/> to PostgreSQL in one transaction.
/// The context is built without <c>AuditSaveChangesInterceptor</c>: a bulk load is
/// not a user action, and auditing it would add an audit row for every inserted row.
/// </summary>
public static class DatasetWriter
{
    private const int ChunkSize = 1000;

    public static ForensicGraphDbContext CreateContext(string connectionString)
    {
        var options = new DbContextOptionsBuilder<ForensicGraphDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsAssembly(
                typeof(ForensicGraphDbContext).Assembly.GetName().Name))
            .Options;
        var db = new ForensicGraphDbContext(options);
        db.ChangeTracker.AutoDetectChangesEnabled = false;
        return db;
    }

    public static async Task<bool> HasDataAsync(ForensicGraphDbContext db, CancellationToken cancellationToken) =>
        await db.CrimeEvents.AnyAsync(cancellationToken)
        || await db.Persons.AnyAsync(cancellationToken)
        || await db.Locations.AnyAsync(cancellationToken);

    /// <summary>
    /// Inserts the dataset. With <paramref name="wipe"/> the data tables are emptied
    /// first; users and the audit log are kept.
    /// </summary>
    public static async Task WriteAsync(
        ForensicGraphDbContext db,
        SyntheticDataset dataset,
        bool wipe,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (wipe)
        {
            await db.Database.ExecuteSqlRawAsync(
                "TRUNCATE event_persons, event_links, person_associations, dismissed_suggestions, event_link_suggestions, "
                + "event_link_model_runs, dismissed_event_suggestions, case_forecasts, forecast_runs, crime_events, locations, persons",
                cancellationToken);
        }

        await InsertAsync(db, dataset.Persons, cancellationToken);
        await InsertAsync(db, dataset.Locations, cancellationToken);
        await InsertAsync(db, dataset.Events, cancellationToken);
        await InsertAsync(db, dataset.Participants, cancellationToken);
        await InsertAsync(db, dataset.Links, cancellationToken);
        await InsertAsync(db, dataset.Associations, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static async Task InsertAsync<T>(
        ForensicGraphDbContext db,
        IReadOnlyList<T> rows,
        CancellationToken cancellationToken)
        where T : class
    {
        var set = db.Set<T>();
        for (var start = 0; start < rows.Count; start += ChunkSize)
        {
            for (var i = start; i < Math.Min(start + ChunkSize, rows.Count); i++)
            {
                set.Add(rows[i]);
            }

            await db.SaveChangesAsync(cancellationToken);
            db.ChangeTracker.Clear();
        }
    }
}
