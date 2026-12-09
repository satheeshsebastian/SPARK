using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Spark.Domain.Pricing;

namespace Spark.Infrastructure.Pricing;

/// <summary>Schema: PackageQuotes, the server-issued quotes (id, owner, config version, totals in minor units, itemized lines as JSON, expiry).</summary>
public sealed class QuoteCalculatorConfiguration : IEntityTypeConfiguration<PackageQuote>
{
    public void Configure(EntityTypeBuilder<PackageQuote> b)
    {
        b.ToTable("PackageQuotes");
        b.HasKey(q => q.Id);
        b.Property(q => q.Id).HasMaxLength(40);
        b.Property(q => q.ConfigVersion).HasMaxLength(40).IsRequired();
        b.Property(q => q.Currency).HasMaxLength(3).IsRequired();
        b.Property(q => q.LinesJson).IsRequired();
        b.HasIndex(q => new { q.AccountId, q.CreatedUtc });
    }
}
