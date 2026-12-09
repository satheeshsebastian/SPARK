using Microsoft.EntityFrameworkCore;
using Spark.Application;
using Spark.Application.Plans;
using Spark.Domain.Plans;
using Spark.Infrastructure.Persistence;

namespace Spark.Infrastructure.Plans;

/// <summary>EF Core specialty-request repository; every query is scoped to the owning account. Registered by the IApplicationService scan.</summary>
public sealed class SpecialtyRequestRepository(SparkDbContext db) : ISpecialtyRequestRepository, IApplicationService
{
    public Task<PlanLine?> FindOwnedLineAsync(Guid accountId, Guid planLineId, CancellationToken ct = default) =>
        db.Set<PlanLine>().AsNoTracking().FirstOrDefaultAsync(l => l.Id == planLineId && l.AccountId == accountId, ct);

    public async Task AddAsync(SpecialtyRequest request, CancellationToken ct = default)
    {
        db.Set<SpecialtyRequest>().Add(request);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<SpecialtyRequest>> ListAsync(Guid accountId, Guid planId, CancellationToken ct = default) =>
        (await db.Set<SpecialtyRequest>().AsNoTracking().Where(r => r.AccountId == accountId && r.PlanId == planId).ToListAsync(ct))
            .OrderBy(r => r.CreatedUtc).ToList();
}
