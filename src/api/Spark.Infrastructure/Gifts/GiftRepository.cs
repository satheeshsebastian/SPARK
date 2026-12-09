using Microsoft.EntityFrameworkCore;
using Spark.Application;
using Spark.Application.Gifts;
using Spark.Domain.Gifts;
using Spark.Infrastructure.Persistence;

namespace Spark.Infrastructure.Gifts;

/// <summary>EF Core gift repository. Registered by the IApplicationService scan.</summary>
public sealed class GiftRepository(SparkDbContext db) : IGiftRepository, IApplicationService
{
    public async Task AddAsync(Gift gift, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(gift);
        db.Set<Gift>().Add(gift);
        await db.SaveChangesAsync(ct);
    }

    public Task<Gift?> FindByCartLineAsync(Guid accountId, Guid cartLineId, CancellationToken ct = default) =>
        db.Set<Gift>().FirstOrDefaultAsync(g => g.CartLineId == cartLineId && g.AccountId == accountId, ct);

    public async Task<IReadOnlyList<Gift>> ListScheduledAsync(DateOnly onOrBefore, CancellationToken ct = default) =>
        (await db.Set<Gift>().Where(g => g.Status == GiftStatus.Scheduled && g.SendDate <= onOrBefore).ToListAsync(ct))
            .OrderBy(g => g.SendDate).ThenBy(g => g.CreatedUtc).ToList();

    public async Task SaveAsync(Gift gift, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(gift);
        if (db.Entry(gift).State == EntityState.Detached) db.Set<Gift>().Update(gift);
        await db.SaveChangesAsync(ct);
    }
}
