using ForensicGraph.Domain.CrimeEvents;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ForensicGraph.Infrastructure.Persistence.Configurations;

/// <summary>
/// Tables of the event-link batch job (<c>ml/fgml/events/suggest.py</c>). The job fills
/// them; the application only reads them. Column names are part of that contract.
/// </summary>
internal sealed class EventLinkSuggestionConfiguration :
    IEntityTypeConfiguration<EventLinkSuggestion>,
    IEntityTypeConfiguration<EventLinkModelRun>,
    IEntityTypeConfiguration<DismissedEventSuggestion>
{
    public void Configure(EntityTypeBuilder<EventLinkSuggestion> builder)
    {
        builder.ToTable("event_link_suggestions", t =>
        {
            t.HasCheckConstraint("ck_event_link_suggestions_ordered_pair", "event_a_id < event_b_id");
            t.HasCheckConstraint("ck_event_link_suggestions_probability", "probability >= 0 AND probability <= 1");
        });
        builder.HasKey(s => new { s.EventAId, s.EventBId });
        builder.Property(s => s.EventAId).HasColumnName("event_a_id").HasColumnType("uuid");
        builder.Property(s => s.EventBId).HasColumnName("event_b_id").HasColumnType("uuid");
        builder.Property(s => s.Probability).HasColumnName("probability").HasColumnType("double precision");
        builder.Property(s => s.Explanation).HasColumnName("explanation").HasColumnType("jsonb").IsRequired();
        builder.Property(s => s.ModelRunId).HasColumnName("model_run_id");
        builder.HasIndex(s => s.EventBId).HasDatabaseName("ix_event_link_suggestions_event_b_id");

        // Suggestions go with their events; they are machine output, not audited.
        builder.HasOne<CrimeEvent>().WithMany().HasForeignKey(s => s.EventAId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<CrimeEvent>().WithMany().HasForeignKey(s => s.EventBId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<EventLinkModelRun>().WithMany().HasForeignKey(s => s.ModelRunId).OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<EventLinkModelRun> builder)
    {
        builder.ToTable("event_link_model_runs");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).HasColumnName("id").UseIdentityByDefaultColumn();
        builder.Property(r => r.ComputedAt).HasColumnName("computed_at").HasColumnType("timestamptz");
        builder.Property(r => r.ModelVersion).HasColumnName("model_version").HasMaxLength(64).IsRequired();
        builder.Property(r => r.TrainingPositives).HasColumnName("training_positives");
        builder.Property(r => r.TrainingNegatives).HasColumnName("training_negatives");
        builder.Property(r => r.Candidates).HasColumnName("candidates");
        builder.Property(r => r.Suggestions).HasColumnName("suggestions");
        builder.Property(r => r.Coefficients).HasColumnName("coefficients").HasColumnType("jsonb").IsRequired();
        builder.HasIndex(r => r.ComputedAt).HasDatabaseName("ix_event_link_model_runs_computed_at");
    }

    public void Configure(EntityTypeBuilder<DismissedEventSuggestion> builder)
    {
        builder.ToTable("dismissed_event_suggestions", t =>
        {
            t.HasCheckConstraint("ck_dismissed_event_suggestions_ordered_pair", "event_a_id < event_b_id");
        });
        builder.HasKey(d => new { d.EventAId, d.EventBId });
        builder.Property(d => d.EventAId).HasColumnName("event_a_id").HasColumnType("uuid");
        builder.Property(d => d.EventBId).HasColumnName("event_b_id").HasColumnType("uuid");
        builder.Property(d => d.Reason).HasColumnName("reason").HasColumnType("text");
        builder.Property(d => d.DismissedBy).HasColumnName("dismissed_by")
            .HasMaxLength(DismissedEventSuggestion.DismissedByMaxLength).IsRequired();
        builder.Property(d => d.DismissedAt).HasColumnName("dismissed_at").HasColumnType("timestamptz");
        builder.HasIndex(d => d.EventBId).HasDatabaseName("ix_dismissed_event_suggestions_event_b_id");
        builder.HasOne<CrimeEvent>().WithMany().HasForeignKey(d => d.EventAId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<CrimeEvent>().WithMany().HasForeignKey(d => d.EventBId).OnDelete(DeleteBehavior.Cascade);
    }
}
