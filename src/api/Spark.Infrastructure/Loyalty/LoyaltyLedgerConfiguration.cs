using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Spark.Domain.Loyalty;

namespace Spark.Infrastructure.Loyalty;

/// <summary>Schema: LoyaltyEntries, the append-only ledger. The unique Key makes earn, redeem and refund idempotent per order.</summary>
public sealed class LoyaltyLedgerConfiguration : IEntityTypeConfiguration<LoyaltyEntry>
{
    public void Configure(EntityTypeBuilder<LoyaltyEntry> b)
    {
        b.ToTable("LoyaltyEntries");
        b.HasKey(e => e.Id);
        b.Property(e => e.Kind).HasConversion<string>().HasMaxLength(10);
        b.Property(e => e.OrderRef).HasMaxLength(LoyaltyEntry.MaxRefLength).IsRequired();
        b.Property(e => e.LineRef).HasMaxLength(LoyaltyEntry.MaxRefLength);
        b.Property(e => e.Key).HasMaxLength(200).IsRequired();
        b.Property(e => e.Description).HasMaxLength(LoyaltyEntry.MaxDescriptionLength).IsRequired();
        b.Property(e => e.TierCode).HasMaxLength(20);
        b.Property(e => e.Rate).HasPrecision(8, 4);
        b.HasIndex(e => e.Key).IsUnique();
        b.HasIndex(e => new { e.AccountId, e.At });
    }
}

/// <summary>Schema: LoyaltyRates, earn rate per tier with its effective-from moment.</summary>
public sealed class LoyaltyRateConfiguration : IEntityTypeConfiguration<LoyaltyRate>
{
    public void Configure(EntityTypeBuilder<LoyaltyRate> b)
    {
        b.ToTable("LoyaltyRates");
        b.HasKey(r => r.Id);
        b.Property(r => r.TierCode).HasMaxLength(20).IsRequired();
        b.Property(r => r.EarnRate).HasPrecision(8, 4);
        b.HasIndex(r => new { r.TierCode, r.EffectiveFrom });
    }
}
