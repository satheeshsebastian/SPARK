using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Spark.Domain.Catalog;

namespace Spark.Infrastructure.Catalog;

/// <summary>Schema: CatalogItems (unique SKU), CatalogItemVersions (per-version snapshots) and CatalogItemAudit.</summary>
public sealed class CatalogItemConfiguration : IEntityTypeConfiguration<CatalogItem>, IEntityTypeConfiguration<CatalogItemVersion>,
    IEntityTypeConfiguration<CatalogItemAuditEntry>
{
    public void Configure(EntityTypeBuilder<CatalogItem> b)
    {
        b.ToTable("CatalogItems");
        b.HasKey(i => i.Id);
        b.Property(i => i.Sku).HasMaxLength(40).IsRequired();
        b.Property(i => i.Name).HasMaxLength(CatalogItem.MaxNameLength).IsRequired();
        b.Property(i => i.Category).HasMaxLength(30).IsRequired();
        b.Property(i => i.Unit).HasMaxLength(CatalogItem.MaxUnitLength).IsRequired();
        b.Property(i => i.Description).HasMaxLength(CatalogItem.MaxDescriptionLength);
        b.Property(i => i.ImageUrl).HasMaxLength(CatalogItem.MaxImageUrlLength);
        b.Property(i => i.ImageAlt).HasMaxLength(CatalogItem.MaxAltLength);
        b.HasIndex(i => i.Sku).IsUnique();
    }

    public void Configure(EntityTypeBuilder<CatalogItemVersion> b)
    {
        b.ToTable("CatalogItemVersions");
        b.HasKey(v => v.Id);
        b.Property(v => v.Sku).HasMaxLength(40).IsRequired();
        b.Property(v => v.Name).HasMaxLength(CatalogItem.MaxNameLength).IsRequired();
        b.Property(v => v.Category).HasMaxLength(30).IsRequired();
        b.Property(v => v.Unit).HasMaxLength(CatalogItem.MaxUnitLength).IsRequired();
        b.Property(v => v.Description).HasMaxLength(CatalogItem.MaxDescriptionLength);
        b.Property(v => v.ImageUrl).HasMaxLength(CatalogItem.MaxImageUrlLength);
        b.Property(v => v.ImageAlt).HasMaxLength(CatalogItem.MaxAltLength);
        b.HasIndex(v => new { v.ItemId, v.Version }).IsUnique();
    }

    public void Configure(EntityTypeBuilder<CatalogItemAuditEntry> b)
    {
        b.ToTable("CatalogItemAudit");
        b.HasKey(a => a.Id);
        b.Property(a => a.Action).HasMaxLength(30).IsRequired();
        b.Property(a => a.Sku).HasMaxLength(40).IsRequired();
        b.HasIndex(a => a.ItemId);
    }
}
