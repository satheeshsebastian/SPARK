using Microsoft.EntityFrameworkCore;
using Spark.Application;
using Spark.Application.AdminPricing;
using Spark.Domain.AdminPricing;
using Spark.Domain.Audit;
using Spark.Infrastructure.Persistence;

namespace Spark.Infrastructure.AdminPricing;

/// <summary>EF Core repository for pricing configuration versions. Versions are only added. Registered by the IApplicationService scan.</summary>
public sealed class PricingConfigRepository(SparkDbContext db) : IPricingConfigRepository, IApplicationService
{
    public async Task<IReadOnlyList<PricingConfig>> ListAsync(CancellationToken ct = default) =>
        await db.Set<PricingConfig>().AsNoTracking().OrderBy(c => c.Version).ToListAsync(ct);

    public async Task AddAsync(PricingConfig config, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(config);
        db.Set<PricingConfig>().Add(config);
        await db.SaveChangesAsync(ct);
    }
}

/// <summary>EF Core append-only audit repository: add and list only. Registered by the IApplicationService scan.</summary>
public sealed class AuditRepository(SparkDbContext db) : IAuditRepository, IApplicationService
{
    public async Task AddAsync(AuditEntry entry, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        db.Set<AuditEntry>().Add(entry);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<AuditEntry>> ListAsync(CancellationToken ct = default) =>
        (await db.Set<AuditEntry>().AsNoTracking().ToListAsync(ct)).OrderByDescending(e => e.OccurredUtc).ToList();
}
