using Microsoft.EntityFrameworkCore;
using Spark.Application;
using Spark.Application.Payments;
using Spark.Domain.Payments;
using Spark.Infrastructure.Persistence;

namespace Spark.Infrastructure.Payments;

/// <summary>EF Core repository of installment plans, their installments and the past-due staff queue. Plans are tracked so charge results are saved.</summary>
public sealed class InstallmentPlanRepository(SparkDbContext db) : IInstallmentPlanRepository, IApplicationService
{
    public async Task<IReadOnlyList<PaymentSession>> ListUnplannedOrdersAsync(Guid? accountId, CancellationToken ct = default)
    {
        var planned = db.Set<InstallmentPlan>().Select(p => p.OrderId);
        var query = db.Set<PaymentSession>().AsNoTracking()
            .Where(s => s.Status == PaymentStatus.Confirmed && s.PayMode == PayModes.Installments && !planned.Contains(s.Id));
        if (accountId is { } id) query = query.Where(s => s.AccountId == id);
        return await query.ToListAsync(ct);
    }

    public async Task<IReadOnlyList<InstallmentPlan>> ListByAccountAsync(Guid accountId, CancellationToken ct = default) =>
        await db.Set<InstallmentPlan>().Include(p => p.Installments).Where(p => p.AccountId == accountId).ToListAsync(ct);

    public Task<InstallmentPlan?> FindAsync(Guid accountId, Guid planId, CancellationToken ct = default) =>
        db.Set<InstallmentPlan>().Include(p => p.Installments).FirstOrDefaultAsync(p => p.Id == planId && p.AccountId == accountId, ct);

    public async Task<IReadOnlyList<InstallmentPlan>> ListDueAsync(DateOnly today, CancellationToken ct = default) =>
        await db.Set<InstallmentPlan>().Include(p => p.Installments)
            .Where(p => p.Installments.Any(i => i.Status == InstallmentStatus.Scheduled && i.DueDate <= today)).ToListAsync(ct);

    public async Task AddAsync(InstallmentPlan plan, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        db.Set<InstallmentPlan>().Add(plan);
        await db.SaveChangesAsync(ct);
    }

    public async Task SaveAsync(CancellationToken ct = default) => await db.SaveChangesAsync(ct);

    public Task AddPastDueAsync(PastDueItem item, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        db.Set<PastDueItem>().Add(item);
        return Task.CompletedTask; // saved together with the installment's status by SaveAsync
    }

    public async Task<IReadOnlyList<PastDueItem>> ListPastDueAsync(IReadOnlyCollection<Guid>? locationIds, CancellationToken ct = default)
    {
        var query = db.Set<PastDueItem>().AsNoTracking();
        if (locationIds is not null) query = query.Where(i => i.LocationId != null && locationIds.Contains(i.LocationId.Value));
        return await query.ToListAsync(ct);
    }
}
