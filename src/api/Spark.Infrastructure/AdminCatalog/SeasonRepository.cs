using Microsoft.EntityFrameworkCore;
using Spark.Application;
using Spark.Application.AdminCatalog;
using Spark.Domain.AdminCatalog;
using Spark.Infrastructure.Persistence;

namespace Spark.Infrastructure.AdminCatalog;

/// <summary>EF Core season repository; registered by the IApplicationService scan of Infrastructure.</summary>
public sealed class SeasonRepository(SparkDbContext db) : ISeasonRepository, IApplicationService
{
    public async Task<IReadOnlyList<Season>> ListAsync(CancellationToken ct = default) =>
        await db.Set<Season>().AsNoTracking().ToListAsync(ct);

    public Task<Season?> FindAsync(Guid id, CancellationToken ct = default) =>
        db.Set<Season>().FirstOrDefaultAsync(s => s.Id == id, ct);

    public Task<bool> ExistsAsync(string collection, int year, Guid? exceptId, CancellationToken ct = default) =>
        db.Set<Season>().AnyAsync(s => s.Collection == collection && s.Year == year && s.Id != exceptId, ct);

    public async Task AddAsync(Season season, CancellationToken ct = default)
    {
        db.Set<Season>().Add(season);
        await db.SaveChangesAsync(ct);
    }

    public async Task SaveAsync(Season season, CancellationToken ct = default)
    {
        if (db.Entry(season).State == EntityState.Detached) db.Set<Season>().Update(season);
        await db.SaveChangesAsync(ct);
    }
}
