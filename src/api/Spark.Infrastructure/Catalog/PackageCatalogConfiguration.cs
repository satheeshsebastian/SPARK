using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Spark.Domain.Packages;

namespace Spark.Infrastructure.Catalog;

/// <summary>
/// Read-model configuration of the customer catalog. The catalog has no table of its own: it is a projection over
/// <see cref="Package"/> (US-009). This adds the composite index that serves the catalog query (published packages by collection and
/// season window) on top of the base mapping in <c>PackageConfiguration</c>; discovered by the assembly scan in SparkDbContext.
/// </summary>
public sealed class PackageCatalogConfiguration : IEntityTypeConfiguration<Package>
{
    /// <summary>Name of the catalog read index.</summary>
    public const string CatalogIndexName = "IX_Packages_Catalog";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Package> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.HasIndex(p => new { p.Status, p.Collection, p.SeasonWindowId }).HasDatabaseName(CatalogIndexName);
    }
}
