using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Spark.Domain.Checkout;

namespace Spark.Infrastructure.Checkout;

/// <summary>Schema: CheckoutValidations, one row per successful checkout validation with its order-snapshot JSON.</summary>
public sealed class CheckoutValidationConfiguration : IEntityTypeConfiguration<CheckoutValidation>
{
    public void Configure(EntityTypeBuilder<CheckoutValidation> b)
    {
        b.ToTable("CheckoutValidations");
        b.HasKey(v => v.Id);
        b.Property(v => v.SnapshotJson).IsRequired();
        b.HasIndex(v => v.AccountId);
    }
}
