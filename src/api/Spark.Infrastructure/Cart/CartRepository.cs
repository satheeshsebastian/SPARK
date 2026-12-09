using Microsoft.EntityFrameworkCore;
using Spark.Application;
using Spark.Application.Cart;
using Spark.Domain.Cart;
using Spark.Infrastructure.Persistence;

namespace Spark.Infrastructure.Cart;

/// <summary>EF Core cart repository; every query is scoped to the owning account. Registered by the IApplicationService scan.</summary>
public sealed class CartRepository(SparkDbContext db) : ICartRepository, IApplicationService
{
    public async Task<IReadOnlyList<CartLine>> ListAsync(Guid accountId, CancellationToken ct = default) =>
        (await db.Set<CartLine>().AsNoTracking().Where(l => l.AccountId == accountId).ToListAsync(ct))
            .OrderBy(l => l.CreatedUtc).ThenBy(l => l.Id).ToList();

    public Task<CartLine?> FindAsync(Guid accountId, Guid lineId, CancellationToken ct = default) =>
        db.Set<CartLine>().FirstOrDefaultAsync(l => l.Id == lineId && l.AccountId == accountId, ct);

    public async Task AddAsync(CartLine line, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(line);
        db.Set<CartLine>().Add(line);
        await db.SaveChangesAsync(ct);
    }

    public async Task SaveAsync(CartLine line, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (db.Entry(line).State == EntityState.Detached) db.Set<CartLine>().Update(line);
        await db.SaveChangesAsync(ct);
    }

    public async Task RemoveAsync(CartLine line, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(line);
        db.Set<CartLine>().Remove(line);
        await db.SaveChangesAsync(ct);
    }
}
