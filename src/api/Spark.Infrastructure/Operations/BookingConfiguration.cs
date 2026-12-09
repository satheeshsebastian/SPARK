using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Spark.Domain.Operations;

namespace Spark.Infrastructure.Operations;

/// <summary>
/// Schema of location staff operations: ServiceAreaCapacities (unique per location, area and date), OrderStatusUpdates, OrderRefunds and
/// SpecialtyQuotes (one per request). Status updates and refunds are append-only.
/// </summary>
public sealed class BookingConfiguration :
    IEntityTypeConfiguration<ServiceAreaCapacity>, IEntityTypeConfiguration<OrderStatusUpdate>, IEntityTypeConfiguration<OrderRefund>, IEntityTypeConfiguration<SpecialtyQuote>
{
    public void Configure(EntityTypeBuilder<ServiceAreaCapacity> b)
    {
        b.ToTable("ServiceAreaCapacities");
        b.HasKey(c => c.Id);
        b.Property(c => c.PostalCode).HasMaxLength(5).IsRequired();
        b.HasIndex(c => new { c.LocationId, c.PostalCode, c.Date }).IsUnique();
    }

    public void Configure(EntityTypeBuilder<OrderStatusUpdate> b)
    {
        b.ToTable("OrderStatusUpdates");
        b.HasKey(u => u.Id);
        b.Property(u => u.Status).HasMaxLength(20).IsRequired();
        b.Property(u => u.Note).HasMaxLength(Booking.MaxNoteLength);
        b.HasIndex(u => new { u.OrderId, u.AtUtc });
    }

    public void Configure(EntityTypeBuilder<OrderRefund> b)
    {
        b.ToTable("OrderRefunds");
        b.HasKey(r => r.Id);
        b.Property(r => r.OrderNumber).HasMaxLength(20).IsRequired();
        b.Property(r => r.Reason).HasMaxLength(Booking.MaxReasonLength).IsRequired();
        b.HasIndex(r => r.OrderId);
    }

    public void Configure(EntityTypeBuilder<SpecialtyQuote> b)
    {
        b.ToTable("SpecialtyQuotes");
        b.HasKey(q => q.Id);
        b.HasIndex(q => q.SpecialtyRequestId).IsUnique();
    }
}
