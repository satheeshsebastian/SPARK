using Microsoft.EntityFrameworkCore;
using Spark.Application;
using Spark.Application.Plans;
using Spark.Domain.Plans;
using Spark.Infrastructure.Persistence;

namespace Spark.Infrastructure.Plans;

/// <summary>EF Core package-selection repository; every query is scoped to the owning account. Registered by the IApplicationService scan.</summary>
public sealed class PackageSelectionRepository(SparkDbContext db) : IPackageSelectionRepository, IApplicationService
{
    public Task<PackageSelection?> FindByLineAsync(Guid accountId, Guid planLineId, CancellationToken ct = default) =>
        db.Set<PackageSelection>().FirstOrDefaultAsync(s => s.AccountId == accountId && s.PlanLineId == planLineId, ct);

    public async Task AddAsync(PackageSelection selection, CancellationToken ct = default)
    {
        db.Set<PackageSelection>().Add(selection);
        await db.SaveChangesAsync(ct);
    }

    public async Task SaveAsync(PackageSelection selection, CancellationToken ct = default)
    {
        if (db.Entry(selection).State == EntityState.Detached) db.Set<PackageSelection>().Update(selection);
        await db.SaveChangesAsync(ct);
    }
}
