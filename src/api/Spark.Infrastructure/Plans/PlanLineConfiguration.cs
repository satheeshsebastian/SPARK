using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Spark.Domain.Plans;

namespace Spark.Infrastructure.Plans;

/// <summary>Schema: PlanLines, one row per home, season and year within a customer's plan (unique).</summary>
public sealed class PlanLineConfiguration : IEntityTypeConfiguration<PlanLine>
{
    public void Configure(EntityTypeBuilder<PlanLine> b)
    {
        b.ToTable("PlanLines");
        b.HasKey(l => l.Id);
        b.Property(l => l.Season).HasMaxLength(30).IsRequired();
        b.Property(l => l.PackageName).HasMaxLength(PlanLine.MaxPackageNameLength).IsRequired();
        b.HasIndex(l => new { l.AccountId, l.PlanId, l.HomeId, l.Season, l.Year }).IsUnique();
    }
}
