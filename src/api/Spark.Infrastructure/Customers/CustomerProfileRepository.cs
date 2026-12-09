using Microsoft.EntityFrameworkCore;
using Spark.Application;
using Spark.Application.Customers;
using Spark.Domain.Customers;
using Spark.Domain.Identity;
using Spark.Infrastructure.Persistence;

namespace Spark.Infrastructure.Customers;

/// <summary>EF Core repository; every home query is filtered by the owning account id.</summary>
public sealed class CustomerProfileRepository(SparkDbContext db) : ICustomerProfileRepository, IApplicationService
{
    public async Task<Guid?> FindAccountIdBySessionHashAsync(string sessionTokenHash, DateTimeOffset now, CancellationToken ct = default)
    {
        var rows = await db.Set<Account>().AsNoTracking()
            .Where(a => a.RefreshTokenHash == sessionTokenHash)
            .Select(a => new { a.Id, a.RefreshExpiresAt })
            .ToListAsync(ct);
        var hit = rows.FirstOrDefault(r => r.RefreshExpiresAt is { } e && e > now);
        return hit?.Id;
    }

    public async Task<(string Name, string Email)?> GetAccountContactAsync(Guid accountId, CancellationToken ct = default)
    {
        var a = await db.Set<Account>().AsNoTracking().Where(x => x.Id == accountId).Select(x => new { x.Name, x.Email }).FirstOrDefaultAsync(ct);
        return a is null ? null : (a.Name, a.Email);
    }

    public Task<CustomerProfile?> FindProfileAsync(Guid accountId, CancellationToken ct = default) =>
        db.Set<CustomerProfile>().FirstOrDefaultAsync(p => p.AccountId == accountId, ct);

    public async Task SaveProfileAsync(CustomerProfile profile, CancellationToken ct = default)
    {
        if (db.Entry(profile).State == EntityState.Detached) db.Set<CustomerProfile>().Add(profile);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<CustomerHome>> ListHomesAsync(Guid accountId, CancellationToken ct = default)
    {
        var homes = await db.Set<CustomerHome>().AsNoTracking().Where(h => h.AccountId == accountId).ToListAsync(ct);
        return homes.OrderBy(h => h.CreatedAt).ThenBy(h => h.Id).ToList();
    }

    public Task<CustomerHome?> FindHomeAsync(Guid accountId, Guid homeId, CancellationToken ct = default) =>
        db.Set<CustomerHome>().FirstOrDefaultAsync(h => h.Id == homeId && h.AccountId == accountId, ct);

    public async Task AddHomeAsync(CustomerHome home, CancellationToken ct = default)
    {
        db.Set<CustomerHome>().Add(home);
        await db.SaveChangesAsync(ct);
    }

    public async Task SaveHomeAsync(CustomerHome home, CancellationToken ct = default)
    {
        if (db.Entry(home).State == EntityState.Detached) db.Set<CustomerHome>().Update(home);
        await db.SaveChangesAsync(ct);
    }

    public async Task RemoveHomeAsync(CustomerHome home, CancellationToken ct = default)
    {
        db.Set<CustomerHome>().Remove(home);
        await db.SaveChangesAsync(ct);
    }
}
