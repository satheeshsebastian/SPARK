using Microsoft.EntityFrameworkCore;
using Spark.Application;
using Spark.Application.Loyalty;
using Spark.Domain.Loyalty;
using Spark.Infrastructure.Persistence;

namespace Spark.Infrastructure.Loyalty;

/// <summary>EF Core repository for the loyalty ledger and tier rates. Registered by the IApplicationService scan.</summary>
public sealed class LoyaltyLedgerRepository(SparkDbContext db) : ILoyaltyLedgerRepository, IApplicationService
{
    public async Task<IReadOnlyList<LoyaltyEntry>> ListAsync(Guid accountId, CancellationToken ct = default) =>
        await db.Set<LoyaltyEntry>().AsNoTracking().Where(e => e.AccountId == accountId).ToListAsync(ct);

    public Task<LoyaltyEntry?> FindByKeyAsync(string key, CancellationToken ct = default) =>
        db.Set<LoyaltyEntry>().AsNoTracking().FirstOrDefaultAsync(e => e.Key == key, ct);

    public async Task AddAsync(LoyaltyEntry entry, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        db.Set<LoyaltyEntry>().Add(entry);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<LoyaltyRate>> ListRatesAsync(CancellationToken ct = default) =>
        await db.Set<LoyaltyRate>().AsNoTracking().ToListAsync(ct);

    public async Task AddRateAsync(LoyaltyRate rate, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(rate);
        db.Set<LoyaltyRate>().Add(rate);
        await db.SaveChangesAsync(ct);
    }
}
