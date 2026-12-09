using Microsoft.EntityFrameworkCore;
using Spark.Application;
using Spark.Application.Reporting;
using Spark.Domain.Gifts;
using Spark.Domain.Loyalty;
using Spark.Domain.Operations;
using Spark.Infrastructure.Persistence;

namespace Spark.Infrastructure.Reporting;

/// <summary>EF Core read-only queries for reports: refunds, loyalty rows and gift redemptions inside a date range.</summary>
public sealed class RevenueReportRepository(SparkDbContext db) : IRevenueReportRepository, IApplicationService
{
    public async Task<IReadOnlyList<OrderRefund>> ListRefundsAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct = default) =>
        await db.Set<OrderRefund>().AsNoTracking().Where(r => r.AtUtc >= fromUtc && r.AtUtc < toUtc).ToListAsync(ct);

    public async Task<IReadOnlyList<LoyaltyEntry>> ListLoyaltyAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct = default) =>
        await db.Set<LoyaltyEntry>().AsNoTracking().Where(e => e.At >= fromUtc && e.At < toUtc).ToListAsync(ct);

    public async Task<IReadOnlyList<GiftRedemption>> ListGiftRedemptionsAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct = default) =>
        await db.Set<GiftRedemption>().AsNoTracking().Where(g => g.CreatedUtc >= fromUtc && g.CreatedUtc < toUtc).ToListAsync(ct);
}
