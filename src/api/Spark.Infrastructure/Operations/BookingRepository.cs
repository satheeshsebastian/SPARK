using Microsoft.EntityFrameworkCore;
using Spark.Application;
using Spark.Application.Operations;
using Spark.Domain.Customers;
using Spark.Domain.Gifts;
using Spark.Domain.Identity;
using Spark.Domain.Operations;
using Spark.Domain.Orders;
using Spark.Domain.Payments;
using Spark.Domain.Plans;
using Spark.Infrastructure.Persistence;

namespace Spark.Infrastructure.Operations;

/// <summary>EF Core repository for location staff operations. Orders are read only (CONFIRMED payment sessions); status, refunds and quotes are appended.</summary>
public sealed class BookingRepository(SparkDbContext db) : IBookingRepository, IApplicationService
{
    public async Task<IReadOnlyList<OrderSource>> ListConfirmedOrdersAsync(CancellationToken ct = default)
    {
        var sessions = await db.Set<PaymentSession>().AsNoTracking().Where(s => s.Status == PaymentStatus.Confirmed).ToListAsync(ct);
        return await WithCustomersAsync(sessions, ct);
    }

    public async Task<OrderSource?> FindOrderAsync(Guid orderId, CancellationToken ct = default)
    {
        var session = await db.Set<PaymentSession>().AsNoTracking().FirstOrDefaultAsync(s => s.Id == orderId && s.Status == PaymentStatus.Confirmed, ct);
        return session is null ? null : (await WithCustomersAsync([session], ct))[0];
    }

    private async Task<IReadOnlyList<OrderSource>> WithCustomersAsync(List<PaymentSession> sessions, CancellationToken ct)
    {
        var ids = sessions.Select(s => s.AccountId).Distinct().ToList();
        var homes = await db.Set<CustomerHome>().AsNoTracking().Where(h => ids.Contains(h.AccountId)).ToListAsync(ct);
        var profiles = (await db.Set<CustomerProfile>().AsNoTracking().Where(p => ids.Contains(p.AccountId)).ToListAsync(ct)).ToDictionary(p => p.AccountId);
        var accounts = (await db.Set<Account>().AsNoTracking().Where(a => ids.Contains(a.Id)).ToListAsync(ct)).ToDictionary(a => a.Id);
        return sessions.Select(s =>
        {
            profiles.TryGetValue(s.AccountId, out var p);
            accounts.TryGetValue(s.AccountId, out var a);
            return new OrderSource(s, p?.Name ?? a?.Name ?? "Customer", p?.Email ?? a?.Email, p?.Phone, homes.Where(h => h.AccountId == s.AccountId).ToList());
        }).ToList();
    }

    public async Task<IReadOnlyList<OrderStatusUpdate>> ListLatestStatusesAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken ct = default)
    {
        var rows = await db.Set<OrderStatusUpdate>().AsNoTracking().Where(u => orderIds.Contains(u.OrderId)).ToListAsync(ct);
        return rows.GroupBy(u => u.OrderId).Select(g => g.OrderByDescending(u => u.AtUtc).First()).ToList();
    }

    public async Task AddStatusAsync(OrderStatusUpdate update, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(update);
        db.Set<OrderStatusUpdate>().Add(update);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<OrderRefund>> ListRefundsAsync(Guid orderId, CancellationToken ct = default) =>
        (await db.Set<OrderRefund>().AsNoTracking().Where(r => r.OrderId == orderId).ToListAsync(ct)).OrderBy(r => r.AtUtc).ToList();

    public async Task AddRefundAsync(OrderRefund refund, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(refund);
        db.Set<OrderRefund>().Add(refund);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<Guid>> ListSentGiftLinesAsync(IReadOnlyCollection<Guid> lineIds, CancellationToken ct = default) =>
        await db.Set<Gift>().AsNoTracking()
            .Where(g => g.Status == GiftStatus.Sent && g.CartLineId != null && lineIds.Contains(g.CartLineId.Value))
            .Select(g => g.CartLineId!.Value).ToListAsync(ct);

    public async Task<IReadOnlyList<string>> ListOpenRequestNumbersAsync(Guid orderId, CancellationToken ct = default) =>
        await db.Set<ChangeRequest>().AsNoTracking().Where(c => c.OrderId == orderId && c.Status == ChangeRequestStatus.Open).Select(c => c.Number).ToListAsync(ct);

    public async Task<IReadOnlyList<ServiceAreaCapacity>> ListAreaCapacityAsync(Guid locationId, DateOnly from, CancellationToken ct = default) =>
        await db.Set<ServiceAreaCapacity>().AsNoTracking().Where(c => c.LocationId == locationId && c.Date >= from).ToListAsync(ct);

    public Task<ServiceAreaCapacity?> FindAreaCapacityAsync(Guid locationId, string postalCode, DateOnly date, CancellationToken ct = default) =>
        db.Set<ServiceAreaCapacity>().FirstOrDefaultAsync(c => c.LocationId == locationId && c.PostalCode == postalCode && c.Date == date, ct);

    public async Task AddAreaCapacityAsync(ServiceAreaCapacity capacity, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(capacity);
        db.Set<ServiceAreaCapacity>().Add(capacity);
        await db.SaveChangesAsync(ct);
    }

    public async Task SaveAreaCapacityAsync(ServiceAreaCapacity capacity, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(capacity);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<SpecialtySource>> ListSpecialtyAsync(CancellationToken ct = default)
    {
        var requests = await db.Set<SpecialtyRequest>().AsNoTracking().ToListAsync(ct);
        return await WithDetailsAsync(requests, ct);
    }

    public async Task<SpecialtySource?> FindSpecialtyAsync(Guid requestId, CancellationToken ct = default)
    {
        var request = await db.Set<SpecialtyRequest>().AsNoTracking().FirstOrDefaultAsync(r => r.Id == requestId, ct);
        return request is null ? null : (await WithDetailsAsync([request], ct))[0];
    }

    public async Task AddQuoteAsync(SpecialtyQuote quote, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(quote);
        db.Set<SpecialtyQuote>().Add(quote);
        await db.SaveChangesAsync(ct);
    }

    private async Task<IReadOnlyList<SpecialtySource>> WithDetailsAsync(List<SpecialtyRequest> requests, CancellationToken ct)
    {
        var requestIds = requests.Select(r => r.Id).ToList();
        var lineIds = requests.Select(r => r.PlanLineId).Distinct().ToList();
        var accountIds = requests.Select(r => r.AccountId).Distinct().ToList();
        var lines = (await db.Set<PlanLine>().AsNoTracking().Where(l => lineIds.Contains(l.Id)).ToListAsync(ct)).ToDictionary(l => l.Id);
        var homeIds = lines.Values.Select(l => l.HomeId).Distinct().ToList();
        var homes = (await db.Set<CustomerHome>().AsNoTracking().Where(h => homeIds.Contains(h.Id)).ToListAsync(ct)).ToDictionary(h => h.Id);
        var profiles = (await db.Set<CustomerProfile>().AsNoTracking().Where(p => accountIds.Contains(p.AccountId)).ToListAsync(ct)).ToDictionary(p => p.AccountId);
        var accounts = (await db.Set<Account>().AsNoTracking().Where(a => accountIds.Contains(a.Id)).ToListAsync(ct)).ToDictionary(a => a.Id);
        var quotes = (await db.Set<SpecialtyQuote>().AsNoTracking().Where(q => requestIds.Contains(q.SpecialtyRequestId)).ToListAsync(ct)).ToDictionary(q => q.SpecialtyRequestId);
        return requests.OrderBy(r => r.CreatedUtc).Select(r =>
        {
            CustomerHome? home = lines.TryGetValue(r.PlanLineId, out var line) && homes.TryGetValue(line.HomeId, out var h) ? h : null;
            var name = profiles.TryGetValue(r.AccountId, out var p) ? p.Name : accounts.TryGetValue(r.AccountId, out var a) ? a.Name : "Customer";
            return new SpecialtySource(r, name, home, quotes.GetValueOrDefault(r.Id));
        }).ToList();
    }
}
