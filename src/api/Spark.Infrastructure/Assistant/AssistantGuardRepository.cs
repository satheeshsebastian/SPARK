using Microsoft.EntityFrameworkCore;
using Spark.Application;
using Spark.Application.Assistant;
using Spark.Domain.Assistant;
using Spark.Infrastructure.Persistence;

namespace Spark.Infrastructure.Assistant;

/// <summary>EF Core repository for assistant hand-offs; every query is parameterized and scoped by account or by the staff member's locations.</summary>
public sealed class AssistantGuardRepository(SparkDbContext db) : IAssistantGuardRepository, IApplicationService
{
    public async Task AddHandoffAsync(AssistantHandoff handoff, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(handoff);
        db.Set<AssistantHandoff>().Add(handoff);
        await db.SaveChangesAsync(ct);
    }

    public Task<AssistantHandoff?> FindOpenBySessionAsync(Guid accountId, Guid sessionId, CancellationToken ct = default) =>
        db.Set<AssistantHandoff>().AsNoTracking()
            .FirstOrDefaultAsync(h => h.AccountId == accountId && h.SessionId == sessionId && h.Status == AssistantHandoff.OpenStatus, ct);

    public async Task<AssistantSession?> LatestSessionAsync(Guid accountId, CancellationToken ct = default) =>
        (await db.Set<AssistantSession>().AsNoTracking().Where(s => s.AccountId == accountId).ToListAsync(ct)).OrderByDescending(s => s.CreatedUtc).FirstOrDefault();

    public async Task<IReadOnlyList<AssistantHandoff>> ListOpenAsync(IReadOnlyCollection<Guid>? locationIds, CancellationToken ct = default)
    {
        var query = db.Set<AssistantHandoff>().AsNoTracking().Where(h => h.Status == AssistantHandoff.OpenStatus);
        if (locationIds is not null)
        {
            var ids = locationIds.ToList();
            query = query.Where(h => h.LocationId != null && ids.Contains(h.LocationId.Value));
        }
        return (await query.ToListAsync(ct)).OrderBy(h => h.CreatedUtc).ToList();
    }
}
