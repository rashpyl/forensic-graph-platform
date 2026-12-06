using ForensicGraph.Domain.Locations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ForensicGraph.Infrastructure.Persistence.Configurations;

internal sealed class LocationConfiguration : IEntityTypeConfiguration<Location>
{
    public void Configure(EntityTypeBuilder<Location> builder)
    {
        builder.ToTable("locations", t =>
        {
            t.HasCheckConstraint("ck_locations_latitude", "latitude BETWEEN -90 AND 90");
            t.HasCheckConstraint("ck_locations_longitude", "longitude BETWEEN -180 AND 180");
        });

        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id)
            .HasColumnName("id")
            .HasColumnType("uuid")
            .ValueGeneratedNever();

        builder.Property(l => l.Latitude)
            .HasColumnName("latitude")
            .HasColumnType("double precision")
            .IsRequired();

        builder.Property(l => l.Longitude)
            .HasColumnName("longitude")
            .HasColumnType("double precision")
            .IsRequired();

        builder.Property(l => l.Address)
            .HasColumnName("address")
            .HasColumnType("text");

        builder.Property(l => l.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .IsRequired();

        // Serves the bounding-box prefilter of the 50 m rule.
        builder.HasIndex(l => new { l.Latitude, l.Longitude })
            .HasDatabaseName("ix_locations_latitude_longitude");
    }
}
