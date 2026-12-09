using Microsoft.EntityFrameworkCore;
using Spark.Application;
using Spark.Application.Gifts;
using Spark.Domain.Gifts;
using Spark.Infrastructure.Persistence;

namespace Spark.Infrastructure.Gifts;

/// <summary>EF Core gift redemption (booking) repository. Registered by the IApplicationService scan.</summary>
public sealed class GiftRedemptionRepository(SparkDbContext db) : IGiftRedemptionRepository, IApplicationService
{
    public Task<Gift?> FindGiftByTokenAsync(string token, CancellationToken ct = default) =>
        db.Set<Gift>().AsNoTracking().FirstOrDefaultAsync(g => g.Token == token, ct);

    public Task<GiftRedemption?> FindByGiftAsync(Guid giftId, CancellationToken ct = default) =>
        db.Set<GiftRedemption>().AsNoTracking().FirstOrDefaultAsync(r => r.GiftId == giftId, ct);

    public async Task<IReadOnlyDictionary<DateOnly, int>> CountByDateAsync(Guid locationId, DateOnly from, CancellationToken ct = default) =>
        (await db.Set<GiftRedemption>().AsNoTracking().Where(r => r.LocationId == locationId && r.ServiceDate >= from).Select(r => r.ServiceDate).ToListAsync(ct))
            .GroupBy(d => d).ToDictionary(g => g.Key, g => g.Count());

    public async Task<bool> TryAddAsync(GiftRedemption redemption, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(redemption);
        if (await db.Set<GiftRedemption>().AnyAsync(r => r.GiftId == redemption.GiftId, ct)) return false;
        db.Set<GiftRedemption>().Add(redemption);
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException)
        {
            // The unique index on GiftId decided a race: the other redemption won.
            db.Entry(redemption).State = EntityState.Detached;
            if (await db.Set<GiftRedemption>().AnyAsync(r => r.GiftId == redemption.GiftId, ct)) return false;
            throw;
        }
    }
}
