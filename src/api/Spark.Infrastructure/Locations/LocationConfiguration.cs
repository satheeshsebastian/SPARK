using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Spark.Domain.Locations;

namespace Spark.Infrastructure.Locations;

/// <summary>Schema: Locations (name, IANA time zone, service-area ZIP list, default capacity, active flag).</summary>
public sealed class LocationConfiguration : IEntityTypeConfiguration<Location>
{
    public void Configure(EntityTypeBuilder<Location> b)
    {
        b.ToTable("Locations");
        b.HasKey(l => l.Id);
        b.Property(l => l.Name).HasMaxLength(Location.MaxNameLength).IsRequired();
        b.Property(l => l.TimeZone).HasMaxLength(50).IsRequired();
        b.Property(l => l.PostalCodesCsv).HasMaxLength(2000).IsRequired();
        b.Ignore(l => l.PostalCodes);
        b.HasIndex(l => l.Active);
    }
}
