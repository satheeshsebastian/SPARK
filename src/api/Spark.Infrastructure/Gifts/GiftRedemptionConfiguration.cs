using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Spark.Domain.Gifts;

namespace Spark.Infrastructure.Gifts;

/// <summary>Schema: GiftRedemptions, one booking row per redeemed gift (unique per gift, so a gift cannot be redeemed twice).</summary>
public sealed class GiftRedemptionConfiguration : IEntityTypeConfiguration<GiftRedemption>
{
    public void Configure(EntityTypeBuilder<GiftRedemption> b)
    {
        b.ToTable("GiftRedemptions");
        b.HasKey(r => r.Id);
        b.Ignore(r => r.RoomTypes);
        b.Property(r => r.LocationName).HasMaxLength(100).IsRequired();
        b.Property(r => r.Street).HasMaxLength(GiftRedemption.MaxStreetLength).IsRequired();
        b.Property(r => r.City).HasMaxLength(GiftRedemption.MaxCityLength).IsRequired();
        b.Property(r => r.Zip).HasMaxLength(5).IsRequired();
        b.Property(r => r.Status).HasMaxLength(20).IsRequired();
        b.Property(r => r.RoomTypesJson).IsRequired();
        b.HasIndex(r => r.GiftId).IsUnique();
        b.HasIndex(r => new { r.LocationId, r.ServiceDate });
    }
}
