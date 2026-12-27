using ForensicGraph.Domain.Persons;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ForensicGraph.Infrastructure.Persistence.Configurations;

internal sealed class DismissedSuggestionConfiguration : IEntityTypeConfiguration<DismissedSuggestion>
{
    public void Configure(EntityTypeBuilder<DismissedSuggestion> builder)
    {
        builder.ToTable("dismissed_suggestions", t =>
        {
            // Same rule as person_associations: one row per unordered pair.
            t.HasCheckConstraint("ck_dismissed_suggestions_ordered_pair", "person_a_id < person_b_id");
        });

        builder.HasKey(d => new { d.PersonAId, d.PersonBId });

        builder.Property(d => d.PersonAId)
            .HasColumnName("person_a_id")
            .HasColumnType("uuid")
            .IsRequired();

        builder.Property(d => d.PersonBId)
            .HasColumnName("person_b_id")
            .HasColumnType("uuid")
            .IsRequired();

        builder.Property(d => d.Reason)
            .HasColumnName("reason")
            .HasColumnType("text");

        builder.Property(d => d.DismissedBy)
            .HasColumnName("dismissed_by")
            .HasMaxLength(DismissedSuggestion.DismissedByMaxLength)
            .IsRequired();

        builder.Property(d => d.DismissedAt)
            .HasColumnName("dismissed_at")
            .HasColumnType("timestamptz")
            .IsRequired();

        // The primary key already covers lookups by person_a_id.
        builder.HasIndex(d => d.PersonBId)
            .HasDatabaseName("ix_dismissed_suggestions_person_b_id");

        builder.HasOne<Person>()
            .WithMany()
            .HasForeignKey(d => d.PersonAId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Person>()
            .WithMany()
            .HasForeignKey(d => d.PersonBId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
