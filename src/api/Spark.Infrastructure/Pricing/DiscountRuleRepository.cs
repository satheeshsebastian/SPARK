using Microsoft.EntityFrameworkCore;
using Spark.Application;
using Spark.Application.Pricing;
using Spark.Domain.Pricing;
using Spark.Infrastructure.Persistence;

namespace Spark.Infrastructure.Pricing;

/// <summary>EF Core repository for discount rules and the global cap. Registered by the IApplicationService scan.</summary>
public sealed class DiscountRuleRepository(SparkDbContext db) : IDiscountRuleRepository, IApplicationService
{
    public async Task<IReadOnlyList<DiscountRule>> ListAsync(CancellationToken ct = default) =>
        await db.Set<DiscountRule>().AsNoTracking().ToListAsync(ct);

    public Task<DiscountRule?> FindAsync(Guid id, CancellationToken ct = default) =>
        db.Set<DiscountRule>().FirstOrDefaultAsync(r => r.Id == id, ct);

    public async Task AddAsync(DiscountRule rule, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(rule);
        db.Set<DiscountRule>().Add(rule);
        await db.SaveChangesAsync(ct);
    }

    public async Task SaveAsync(DiscountRule rule, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(rule);
        await db.SaveChangesAsync(ct);
    }

    public async Task<DiscountCap> GetCapAsync(CancellationToken ct = default) =>
        await db.Set<DiscountCap>().FirstOrDefaultAsync(c => c.Id == DiscountCap.SingletonId, ct) ?? DiscountCap.Default();

    public async Task SaveCapAsync(DiscountCap cap, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(cap);
        if (db.Entry(cap).State == EntityState.Detached) db.Set<DiscountCap>().Add(cap);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Orders are not part of the platform yet (checkout comes later), so every customer is a first-time customer until an order store exists.</summary>
    public Task<int> PriorOrderCountAsync(Guid accountId, CancellationToken ct = default) => Task.FromResult(0);
}
