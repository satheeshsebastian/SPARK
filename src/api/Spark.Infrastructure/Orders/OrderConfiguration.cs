using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Spark.Domain.Orders;

namespace Spark.Infrastructure.Orders;

/// <summary>Schema: ChangeRequests, one row per customer request, indexed by order, account and location (staff queue). Orders live in PaymentSessions.</summary>
public sealed class OrderConfiguration : IEntityTypeConfiguration<ChangeRequest>
{
    public void Configure(EntityTypeBuilder<ChangeRequest> b)
    {
        b.ToTable("ChangeRequests");
        b.HasKey(c => c.Id);
        b.Property(c => c.Number).HasMaxLength(20).IsRequired();
        b.Property(c => c.Type).HasMaxLength(10).IsRequired();
        b.Property(c => c.Reason).HasMaxLength(ChangeRequest.MaxReasonLength).IsRequired();
        b.Property(c => c.Status).HasMaxLength(10).IsRequired();
        b.HasIndex(c => c.Number).IsUnique();
        b.HasIndex(c => new { c.AccountId, c.OrderId });
        b.HasIndex(c => new { c.LocationId, c.Status });
    }
}
