using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Spark.Domain.Pricing;

namespace Spark.Infrastructure.Pricing;

/// <summary>Schema: DiscountRules (name, type, percentage, eligibility threshold, validity window, priority).</summary>
public sealed class DiscountRuleConfiguration : IEntityTypeConfiguration<DiscountRule>
{
    public void Configure(EntityTypeBuilder<DiscountRule> b)
    {
        b.ToTable("DiscountRules");
        b.HasKey(r => r.Id);
        b.Property(r => r.Name).HasMaxLength(DiscountRule.MaxNameLength).IsRequired();
        b.Property(r => r.Type).HasConversion<string>().HasMaxLength(20);
        b.Property(r => r.Value).HasPrecision(5, 2);
        b.HasIndex(r => new { r.Active, r.Priority });
    }
}

/// <summary>Schema: DiscountCaps, the single global cap row (Id 1).</summary>
public sealed class DiscountCapConfiguration : IEntityTypeConfiguration<DiscountCap>
{
    public void Configure(EntityTypeBuilder<DiscountCap> b)
    {
        b.ToTable("DiscountCaps");
        b.HasKey(c => c.Id);
        b.Property(c => c.Id).ValueGeneratedNever();
        b.Property(c => c.MaxDiscountPct).HasPrecision(5, 2);
    }
}
