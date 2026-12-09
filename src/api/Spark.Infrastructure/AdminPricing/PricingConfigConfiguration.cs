using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Spark.Domain.AdminPricing;
using Spark.Domain.Audit;

namespace Spark.Infrastructure.AdminPricing;

/// <summary>Schema: PricingConfigs, one immutable row per saved version (unique version number; JSON columns for the keyed price and rate maps).</summary>
public sealed class PricingConfigConfiguration : IEntityTypeConfiguration<PricingConfig>
{
    public void Configure(EntityTypeBuilder<PricingConfig> b)
    {
        b.ToTable("PricingConfigs");
        b.HasKey(c => c.Id);
        b.Property(c => c.GiftTerms).HasMaxLength(PricingConfig.MaxGiftTermsLength).IsRequired();
        b.Property(c => c.DiscountCapPct).HasPrecision(5, 2);
        b.Property(c => c.AddOnPricesJson).IsRequired();
        b.Property(c => c.FeesJson).IsRequired();
        b.Property(c => c.EligibilityJson).IsRequired();
        b.Property(c => c.LoyaltyRatesJson).IsRequired();
        b.HasIndex(c => c.Version).IsUnique();
        b.HasIndex(c => c.EffectiveFrom);
    }
}

/// <summary>Schema: AuditEntries, append-only (who, when, what, before and after).</summary>
public sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> b)
    {
        b.ToTable("AuditEntries");
        b.HasKey(e => e.Id);
        b.Property(e => e.ActorName).HasMaxLength(120).IsRequired();
        b.Property(e => e.Area).HasMaxLength(20).IsRequired();
        b.Property(e => e.Action).HasMaxLength(AuditEntry.MaxActionLength).IsRequired();
        b.Property(e => e.Before).HasMaxLength(AuditEntry.MaxTextLength);
        b.Property(e => e.After).HasMaxLength(AuditEntry.MaxTextLength);
        b.HasIndex(e => e.OccurredUtc);
    }
}
