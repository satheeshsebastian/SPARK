using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Spark.Domain.AdminCatalog;

namespace Spark.Infrastructure.AdminCatalog;

/// <summary>Schema: Seasons, one row per collection and year (unique).</summary>
public sealed class SeasonConfiguration : IEntityTypeConfiguration<Season>
{
    public void Configure(EntityTypeBuilder<Season> b)
    {
        b.ToTable("Seasons");
        b.HasKey(s => s.Id);
        b.Property(s => s.Collection).HasMaxLength(30).IsRequired();
        b.HasIndex(s => new { s.Collection, s.Year }).IsUnique();
    }
}
