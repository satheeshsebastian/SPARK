using Microsoft.EntityFrameworkCore;
using Spark.Application;
using Spark.Application.Personalization;
using Spark.Domain.Personalization;
using Spark.Infrastructure.Persistence;

namespace Spark.Infrastructure.Personalization;

/// <summary>EF Core repository for <see cref="HomeFeedVisit"/>. Registered by the IApplicationService scan.</summary>
public sealed class HomeFeedRepository(SparkDbContext db) : IHomeFeedRepository, IApplicationService
{
    /// <inheritdoc />
    public Task<HomeFeedVisit?> FindVisitAsync(Guid accountId, CancellationToken ct = default) =>
        db.Set<HomeFeedVisit>().AsNoTracking().FirstOrDefaultAsync(v => v.AccountId == accountId, ct);

    /// <inheritdoc />
    public async Task SaveVisitAsync(HomeFeedVisit visit, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(visit);
        if (await db.Set<HomeFeedVisit>().AnyAsync(v => v.AccountId == visit.AccountId, ct)) db.Set<HomeFeedVisit>().Update(visit);
        else db.Set<HomeFeedVisit>().Add(visit);
        await db.SaveChangesAsync(ct);
    }
}
