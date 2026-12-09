using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Spark.Domain.Locations;

namespace Spark.Infrastructure.Locations;

/// <summary>Schema: LocationDayCapacities (one override per location and date).</summary>
public sealed class AvailabilityConfiguration : IEntityTypeConfiguration<LocationDayCapacity>
{
    public void Configure(EntityTypeBuilder<LocationDayCapacity> b)
    {
        b.ToTable("LocationDayCapacities");
        b.HasKey(c => c.Id);
        b.HasIndex(c => new { c.LocationId, c.Date }).IsUnique();
    }
}
