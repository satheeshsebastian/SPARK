using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Spark.Domain.Operations;
using Spark.Domain.Payments;

namespace Spark.Infrastructure.Reporting;

/// <summary>
/// Schema support for reporting. Reports read PaymentSessions, OrderRefunds, the loyalty ledger and gift redemptions without any table of
/// their own; this adds the indexes their date-range queries use.
/// </summary>
public sealed class RevenueReportConfiguration : IEntityTypeConfiguration<PaymentSession>, IEntityTypeConfiguration<OrderRefund>
{
    public void Configure(EntityTypeBuilder<PaymentSession> b) => b.HasIndex(s => new { s.Status, s.CompletedUtc });

    public void Configure(EntityTypeBuilder<OrderRefund> b) => b.HasIndex(r => r.AtUtc);
}
