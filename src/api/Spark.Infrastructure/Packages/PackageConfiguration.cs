using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Spark.Domain.Packages;

namespace Spark.Infrastructure.Packages;

/// <summary>Schema: Packages, PackageParts (one per kind), PackageScopes, PackageItems, PackagePartPrices (versioned rows) and PackageAudit.</summary>
public sealed class PackageConfiguration : IEntityTypeConfiguration<Package>, IEntityTypeConfiguration<PackagePart>, IEntityTypeConfiguration<PackageScope>,
    IEntityTypeConfiguration<PackageItem>, IEntityTypeConfiguration<PackagePartPrice>, IEntityTypeConfiguration<PackageAuditEntry>
{
    public void Configure(EntityTypeBuilder<Package> b)
    {
        b.ToTable("Packages");
        b.HasKey(p => p.Id);
        b.Property(p => p.Id).ValueGeneratedNever();
        b.Property(p => p.Name).HasMaxLength(Package.MaxNameLength).IsRequired();
        b.Property(p => p.Collection).HasMaxLength(20).IsRequired();
        b.Property(p => p.Description).HasMaxLength(Package.MaxDescriptionLength);
        b.Property(p => p.ImageUrl).HasMaxLength(Package.MaxImageUrlLength);
        b.Property(p => p.ImageAlt).HasMaxLength(Package.MaxAltLength);
        b.Property(p => p.Status).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(p => p.Status);
        b.HasMany(p => p.Parts).WithOne().HasForeignKey(x => x.PackageId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(p => p.Parts).UsePropertyAccessMode(PropertyAccessMode.Field);
        b.HasMany(p => p.Prices).WithOne().HasForeignKey(x => x.PackageId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(p => p.Prices).UsePropertyAccessMode(PropertyAccessMode.Field);
        b.Ignore(p => p.IsOrderable);
    }

    public void Configure(EntityTypeBuilder<PackagePart> b)
    {
        b.ToTable("PackageParts");
        b.HasKey(p => p.Id);
        b.Property(p => p.Id).ValueGeneratedNever();
        b.Property(p => p.Kind).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(p => new { p.PackageId, p.Kind }).IsUnique();
        b.HasMany(p => p.Scopes).WithOne().HasForeignKey(s => s.PartId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(p => p.Scopes).UsePropertyAccessMode(PropertyAccessMode.Field);
    }

    public void Configure(EntityTypeBuilder<PackageScope> b)
    {
        b.ToTable("PackageScopes");
        b.HasKey(s => s.Id);
        b.Property(s => s.Id).ValueGeneratedNever();
        b.HasIndex(s => new { s.PartId, s.RefId }).IsUnique();
        b.HasIndex(s => s.RefId);
        b.HasMany(s => s.Items).WithOne().HasForeignKey(i => i.ScopeId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(s => s.Items).UsePropertyAccessMode(PropertyAccessMode.Field);
    }

    public void Configure(EntityTypeBuilder<PackageItem> b)
    {
        b.ToTable("PackageItems");
        b.HasKey(i => i.Id);
        b.Property(i => i.Id).ValueGeneratedNever();
        b.Property(i => i.QualityNote).HasMaxLength(PackageItem.MaxNoteLength);
        b.HasIndex(i => new { i.ScopeId, i.CatalogItemId, i.TierId }).IsUnique();
        b.HasIndex(i => i.CatalogItemId);
    }

    public void Configure(EntityTypeBuilder<PackagePartPrice> b)
    {
        b.ToTable("PackagePartPrices");
        b.HasKey(p => p.Id);
        b.Property(p => p.Id).ValueGeneratedNever();
        b.Property(p => p.Part).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(p => new { p.PackageId, p.Part, p.TierId, p.Version }).IsUnique();
    }

    public void Configure(EntityTypeBuilder<PackageAuditEntry> b)
    {
        b.ToTable("PackageAudit");
        b.HasKey(a => a.Id);
        b.Property(a => a.Id).ValueGeneratedNever();
        b.Property(a => a.Action).HasMaxLength(30).IsRequired();
        b.HasIndex(a => a.PackageId);
    }
}
