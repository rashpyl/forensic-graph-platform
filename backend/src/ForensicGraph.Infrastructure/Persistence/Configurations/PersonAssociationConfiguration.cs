using ForensicGraph.Domain.Persons;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ForensicGraph.Infrastructure.Persistence.Configurations;

internal sealed class PersonAssociationConfiguration : IEntityTypeConfiguration<PersonAssociation>
{
    public void Configure(EntityTypeBuilder<PersonAssociation> builder)
    {
        builder.ToTable("person_associations", t =>
        {
            // One row per unordered pair: the order rules out both a self-association
            // and a second row with the two persons swapped.
            t.HasCheckConstraint("ck_person_associations_ordered_pair", "person_a_id < person_b_id");
            t.HasCheckConstraint(
                "ck_person_associations_confidence",
                $"confidence BETWEEN {PersonAssociation.MinConfidence} AND {PersonAssociation.MaxConfidence}");
        });

        builder.HasKey(a => new { a.PersonAId, a.PersonBId });

        builder.Property(a => a.PersonAId)
            .HasColumnName("person_a_id")
            .HasColumnType("uuid")
            .IsRequired();

        builder.Property(a => a.PersonBId)
            .HasColumnName("person_b_id")
            .HasColumnType("uuid")
            .IsRequired();

        // Maps to the PostgreSQL system column xmin (no physical column is added).
        builder.Property(a => a.Version).IsRowVersion();

        builder.Property(a => a.Type)
            .HasColumnName("type")
            .HasColumnType("int")
            .HasConversion<int>()
            .IsRequired();

        builder.Property(a => a.Confidence)
            .HasColumnName("confidence")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(a => a.Note)
            .HasColumnName("note")
            .HasColumnType("text");

        builder.Property(a => a.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.Property(a => a.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnType("timestamptz")
            .IsRequired();

        // The primary key already covers lookups by person_a_id.
        builder.HasIndex(a => a.PersonBId)
            .HasDatabaseName("ix_person_associations_person_b_id");

        builder.HasOne<Person>()
            .WithMany()
            .HasForeignKey(a => a.PersonAId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Person>()
            .WithMany()
            .HasForeignKey(a => a.PersonBId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
