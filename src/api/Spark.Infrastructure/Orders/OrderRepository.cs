using Microsoft.EntityFrameworkCore;
using Spark.Application;
using Spark.Application.Orders;
using Spark.Domain.Orders;
using Spark.Domain.Payments;
using Spark.Infrastructure.Persistence;

namespace Spark.Infrastructure.Orders;

/// <summary>EF Core order repository. Orders are CONFIRMED payment sessions; every customer read is scoped to the owning account. Read-only on orders.</summary>
public sealed class OrderRepository(SparkDbContext db) : IOrderRepository, IApplicationService
{
    public async Task<IReadOnlyList<PaymentSession>> ListOrdersAsync(Guid accountId, CancellationToken ct = default) =>
        (await db.Set<PaymentSession>().AsNoTracking()
            .Where(s => s.AccountId == accountId && s.Status == PaymentStatus.Confirmed).ToListAsync(ct))
        .OrderByDescending(s => s.CompletedUtc).ToList();

    public Task<PaymentSession?> FindOrderAsync(Guid accountId, Guid id, CancellationToken ct = default) =>
        db.Set<PaymentSession>().AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == id && s.AccountId == accountId && s.Status == PaymentStatus.Confirmed, ct);

    public async Task<IReadOnlyList<ChangeRequest>> ListRequestsAsync(Guid accountId, CancellationToken ct = default) =>
        (await db.Set<ChangeRequest>().AsNoTracking().Where(c => c.AccountId == accountId).ToListAsync(ct)).OrderByDescending(c => c.CreatedUtc).ToList();

    public async Task<IReadOnlyList<ChangeRequest>> ListOpenByLocationsAsync(IReadOnlyCollection<Guid> locationIds, CancellationToken ct = default) =>
        (await db.Set<ChangeRequest>().AsNoTracking()
            .Where(c => c.Status == ChangeRequestStatus.Open && c.LocationId != null && locationIds.Contains(c.LocationId.Value)).ToListAsync(ct))
        .OrderBy(c => c.CreatedUtc).ToList();

    public async Task AddRequestAsync(ChangeRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        db.Set<ChangeRequest>().Add(request);
        await db.SaveChangesAsync(ct);
    }
}
