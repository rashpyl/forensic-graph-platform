using ForensicGraph.Domain.CrimeEvents;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ForensicGraph.Infrastructure.Persistence.Configurations;

/// <summary>
/// Tables of the forecast batch job (<c>ml/fgml/forecast/job.py</c>). The job fills them;
/// the application only reads them. Column names are part of that contract.
/// </summary>
internal sealed class CaseForecastConfiguration : IEntityTypeConfiguration<CaseForecast>, IEntityTypeConfiguration<ForecastRun>
{
    public void Configure(EntityTypeBuilder<CaseForecast> builder)
    {
        builder.ToTable("case_forecasts", t => t.HasCheckConstraint(
            "ck_case_forecasts_probabilities",
            "probability7 >= 0 AND probability7 <= 1 AND probability30 >= 0 AND probability30 <= 1"));
        builder.HasKey(f => f.Id);
        builder.Property(f => f.Id).HasColumnName("id").UseIdentityByDefaultColumn();
        builder.Property(f => f.EventIds).HasColumnName("event_ids").HasColumnType("uuid[]").IsRequired();
        builder.Property(f => f.LastEventAt).HasColumnName("last_event_at").HasColumnType("timestamptz");
        builder.Property(f => f.Probability7).HasColumnName("probability7").HasColumnType("double precision");
        builder.Property(f => f.Probability30).HasColumnName("probability30").HasColumnType("double precision");
        builder.Property(f => f.Details).HasColumnName("details").HasColumnType("jsonb").IsRequired();
        builder.Property(f => f.RunId).HasColumnName("run_id");
        // An array has no foreign key: a forecast whose events changed is recognised when it is read.
        builder.HasIndex(f => f.EventIds).HasMethod("gin").HasDatabaseName("ix_case_forecasts_event_ids");
        builder.HasOne<ForecastRun>().WithMany().HasForeignKey(f => f.RunId).OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<ForecastRun> builder)
    {
        builder.ToTable("forecast_runs");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).HasColumnName("id").UseIdentityByDefaultColumn();
        builder.Property(r => r.ComputedAt).HasColumnName("computed_at").HasColumnType("timestamptz");
        builder.Property(r => r.AsOf).HasColumnName("as_of").HasColumnType("timestamptz");
        builder.Property(r => r.TimeZone).HasColumnName("time_zone").HasMaxLength(64).IsRequired();
        builder.Property(r => r.ModelVersion).HasColumnName("model_version").HasMaxLength(64).IsRequired();
        builder.Property(r => r.Snapshots).HasColumnName("snapshots");
        builder.Property(r => r.Continued).HasColumnName("continued");
        builder.Property(r => r.Transitions).HasColumnName("transitions");
        builder.Property(r => r.Cases).HasColumnName("cases");
        builder.Property(r => r.Coefficients).HasColumnName("coefficients").HasColumnType("jsonb").IsRequired();
        builder.HasIndex(r => r.ComputedAt).HasDatabaseName("ix_forecast_runs_computed_at");
    }
}
