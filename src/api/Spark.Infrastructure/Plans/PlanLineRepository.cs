using Microsoft.EntityFrameworkCore;
using Spark.Application;
using Spark.Application.Plans;
using Spark.Domain.Plans;
using Spark.Infrastructure.Persistence;

namespace Spark.Infrastructure.Plans;

/// <summary>EF Core plan-line repository; every query is scoped to the owning account. Registered by the IApplicationService scan.</summary>
public sealed class PlanLineRepository(SparkDbContext db) : IPlanLineRepository, IApplicationService
{
    public async Task<IReadOnlyList<PlanLine>> ListAsync(Guid accountId, Guid planId, CancellationToken ct = default) =>
        (await db.Set<PlanLine>().AsNoTracking().Where(l => l.AccountId == accountId && l.PlanId == planId).ToListAsync(ct))
            .OrderBy(l => l.Year).ThenBy(l => l.CreatedUtc).ThenBy(l => l.Season, StringComparer.Ordinal).ToList();

    public Task<PlanLine?> FindAsync(Guid accountId, Guid planId, Guid lineId, CancellationToken ct = default) =>
        db.Set<PlanLine>().FirstOrDefaultAsync(l => l.Id == lineId && l.AccountId == accountId && l.PlanId == planId, ct);

    public async Task AddRangeAsync(IReadOnlyList<PlanLine> lines, CancellationToken ct = default)
    {
        db.Set<PlanLine>().AddRange(lines);
        await db.SaveChangesAsync(ct);
    }

    public async Task SaveAsync(PlanLine line, CancellationToken ct = default)
    {
        if (db.Entry(line).State == EntityState.Detached) db.Set<PlanLine>().Update(line);
        await db.SaveChangesAsync(ct);
    }

    public async Task RemoveAsync(PlanLine line, CancellationToken ct = default)
    {
        db.Set<PlanLine>().Remove(line);
        await db.SaveChangesAsync(ct);
    }
}
