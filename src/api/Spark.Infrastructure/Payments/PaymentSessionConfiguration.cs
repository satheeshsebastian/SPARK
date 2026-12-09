using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Spark.Domain.Payments;

namespace Spark.Infrastructure.Payments;

/// <summary>Schema: PaymentSessions, one row per hosted payment with the order status and its write-once order snapshot. No card columns exist.</summary>
public sealed class PaymentSessionConfiguration : IEntityTypeConfiguration<PaymentSession>
{
    public void Configure(EntityTypeBuilder<PaymentSession> b)
    {
        b.ToTable("PaymentSessions");
        b.HasKey(s => s.Id);
        b.Property(s => s.PayMode).HasMaxLength(20).IsRequired();
        b.Property(s => s.Cadence).HasMaxLength(PaymentSession.MaxCadenceLength);
        b.Property(s => s.Status).HasMaxLength(20).IsRequired();
        b.Property(s => s.ProviderSessionId).HasMaxLength(200).IsRequired();
        b.Property(s => s.LastEventId).HasMaxLength(200);
        b.Property(s => s.FailureReason).HasMaxLength(200);
        b.Property(s => s.OrderNumber).HasMaxLength(20);
        b.Property(s => s.PaymentMethodToken).HasMaxLength(130);
        b.Property(s => s.SnapshotJson).IsRequired()
            .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw); // the order snapshot has no update path
        b.HasIndex(s => s.AccountId);
        b.HasIndex(s => s.ProviderSessionId).IsUnique();
        b.HasIndex(s => s.LastEventId).IsUnique().HasFilter("[LastEventId] IS NOT NULL");
        b.HasIndex(s => s.OrderNumber).IsUnique().HasFilter("[OrderNumber] IS NOT NULL");
    }
}
