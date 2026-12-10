using Microsoft.EntityFrameworkCore;
using Spark.Application;
using Spark.Application.Staffing;
using Spark.Domain.Authorization;
using Spark.Domain.Customers;
using Spark.Domain.Identity;
using Spark.Domain.Operations;
using Spark.Domain.Orders;
using Spark.Domain.Payments;
using Spark.Domain.Staffing;
using Spark.Infrastructure.Persistence;

namespace Spark.Infrastructure.Staffing;

/// <summary>
/// EF Core repository for staff account management and change-request review. It never writes a refund: a decision saves the decision row and
/// moves the request's status only.
/// </summary>
public sealed class StaffAccountRepository(SparkDbContext db) : IStaffAccountRepository, IApplicationService
{
    public async Task<IReadOnlyList<StaffUser>> ListLocationStaffAsync(CancellationToken ct = default) =>
        await db.Set<StaffUser>().AsNoTracking().Where(u => u.Role != StaffRole.CentralAdmin).ToListAsync(ct);

    public Task<StaffUser?> FindStaffAsync(Guid id, CancellationToken ct = default) =>
        db.Set<StaffUser>().FirstOrDefaultAsync(u => u.Id == id, ct);

    public Task<bool> EmailExistsAsync(string normalizedEmail, CancellationToken ct = default) =>
        db.Set<StaffUser>().AnyAsync(u => u.NormalizedEmail == normalizedEmail, ct);

    public async Task AddStaffAsync(StaffUser user, StaffAccountEvent auditEvent, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(auditEvent);
        db.Set<StaffUser>().Add(user);
        db.Set<StaffAccountEvent>().Add(auditEvent);
        await db.SaveChangesAsync(ct);
    }

    public async Task SaveDeactivatedAsync(StaffUser user, StaffAccountEvent auditEvent, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(auditEvent);
        if (db.Entry(user).State == EntityState.Detached) db.Set<StaffUser>().Update(user);
        db.Set<StaffAccountEvent>().Add(auditEvent);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<RequestSource>> ListRequestsAsync(IReadOnlyCollection<Guid>? locationIds, CancellationToken ct = default)
    {
        var query = db.Set<ChangeRequest>().AsNoTracking().AsQueryable();
        if (locationIds is not null) query = query.Where(c => c.LocationId != null && locationIds.Contains(c.LocationId.Value));
        return await WithDetailsAsync(await query.ToListAsync(ct), ct);
    }

    public async Task<RequestSource?> FindRequestAsync(Guid requestId, CancellationToken ct = default)
    {
        var request = await db.Set<ChangeRequest>().AsNoTracking().FirstOrDefaultAsync(c => c.Id == requestId, ct);
        return request is null ? null : (await WithDetailsAsync([request], ct))[0];
    }

    public async Task<IReadOnlyList<RequestSource>> ListRequestsForOrderAsync(Guid orderId, CancellationToken ct = default) =>
        await WithDetailsAsync(await db.Set<ChangeRequest>().AsNoTracking().Where(c => c.OrderId == orderId).ToListAsync(ct), ct);

    public async Task SaveDecisionAsync(Guid requestId, string status, ChangeRequestDecision decision, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(decision);
        var request = await db.Set<ChangeRequest>().FirstAsync(c => c.Id == requestId, ct);
        // The customer's order view reads this status, so the customer sees the outcome. Status has a private setter on the order domain type.
        db.Entry(request).Property(c => c.Status).CurrentValue = status;
        db.Set<ChangeRequestDecision>().Add(decision);
        await db.SaveChangesAsync(ct);
    }

    private async Task<IReadOnlyList<RequestSource>> WithDetailsAsync(List<ChangeRequest> requests, CancellationToken ct)
    {
        var requestIds = requests.Select(r => r.Id).ToList();
        var orderIds = requests.Select(r => r.OrderId).Distinct().ToList();
        var accountIds = requests.Select(r => r.AccountId).Distinct().ToList();
        var decisions = (await db.Set<ChangeRequestDecision>().AsNoTracking().Where(d => requestIds.Contains(d.ChangeRequestId)).ToListAsync(ct)).ToDictionary(d => d.ChangeRequestId);
        var orders = (await db.Set<PaymentSession>().AsNoTracking().Where(s => orderIds.Contains(s.Id)).ToListAsync(ct)).ToDictionary(s => s.Id);
        var refunded = (await db.Set<OrderRefund>().AsNoTracking().Where(r => orderIds.Contains(r.OrderId)).Select(r => r.OrderId).Distinct().ToListAsync(ct)).ToHashSet();
        var profiles = (await db.Set<CustomerProfile>().AsNoTracking().Where(p => accountIds.Contains(p.AccountId)).ToListAsync(ct)).ToDictionary(p => p.AccountId);
        var accounts = (await db.Set<Account>().AsNoTracking().Where(a => accountIds.Contains(a.Id)).ToListAsync(ct)).ToDictionary(a => a.Id);
        return requests.Select(r =>
        {
            profiles.TryGetValue(r.AccountId, out var p);
            accounts.TryGetValue(r.AccountId, out var a);
            orders.TryGetValue(r.OrderId, out var order);
            return new RequestSource(
                r, decisions.GetValueOrDefault(r.Id), order?.OrderNumber ?? "", p?.Name ?? a?.Name ?? "Customer", p?.Email ?? a?.Email, refunded.Contains(r.OrderId));
        }).ToList();
    }
}
