using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Spark.Domain.Catalog;

namespace Spark.Infrastructure.Catalog;

/// <summary>Schema: Tiers (unique code), RoomTypes (unique name per kind), AddOns (unique catalog item), AddOnPackages and CatalogConfigAudit.</summary>
public sealed class TierConfiguration : IEntityTypeConfiguration<Tier>, IEntityTypeConfiguration<RoomType>, IEntityTypeConfiguration<AddOn>,
    IEntityTypeConfiguration<AddOnPackage>, IEntityTypeConfiguration<CatalogConfigAuditEntry>
{
    public void Configure(EntityTypeBuilder<Tier> b)
    {
        b.ToTable("Tiers");
        b.HasKey(t => t.Id);
        b.Property(t => t.Code).HasMaxLength(20).IsRequired();
        b.Property(t => t.Name).HasMaxLength(Tier.MaxNameLength).IsRequired();
        b.Property(t => t.Description).HasMaxLength(Tier.MaxDescriptionLength);
        b.Property(t => t.QualityRules).HasMaxLength(Tier.MaxQualityRulesLength);
        b.HasIndex(t => t.Code).IsUnique();
    }

    public void Configure(EntityTypeBuilder<RoomType> b)
    {
        b.ToTable("RoomTypes");
        b.HasKey(r => r.Id);
        b.Property(r => r.Name).HasMaxLength(RoomType.MaxNameLength).IsRequired();
        b.HasIndex(r => new { r.Kind, r.Name }).IsUnique();
    }

    public void Configure(EntityTypeBuilder<AddOn> b)
    {
        b.ToTable("AddOns");
        b.HasKey(a => a.Id);
        b.HasIndex(a => a.CatalogItemId).IsUnique();
        b.HasMany(a => a.Packages).WithOne().HasForeignKey(p => p.AddOnId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(a => a.Packages).UsePropertyAccessMode(PropertyAccessMode.Field);
        b.Ignore(a => a.PackageIds);
    }

    public void Configure(EntityTypeBuilder<AddOnPackage> b)
    {
        b.ToTable("AddOnPackages");
        b.HasKey(p => p.Id);
        b.Property(p => p.Id).ValueGeneratedNever();
        b.HasIndex(p => new { p.AddOnId, p.PackageId }).IsUnique();
        b.HasIndex(p => p.PackageId);
    }

    public void Configure(EntityTypeBuilder<CatalogConfigAuditEntry> b)
    {
        b.ToTable("CatalogConfigAudit");
        b.HasKey(a => a.Id);
        b.Property(a => a.EntityType).HasMaxLength(20).IsRequired();
        b.Property(a => a.Action).HasMaxLength(30).IsRequired();
        b.Property(a => a.Label).HasMaxLength(100).IsRequired();
        b.HasIndex(a => a.EntityId);
    }
}
