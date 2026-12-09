using Microsoft.EntityFrameworkCore;
using Spark.Application;
using Spark.Application.Payments;
using Spark.Domain.Payments;
using Spark.Infrastructure.Persistence;

namespace Spark.Infrastructure.Payments;

/// <summary>EF Core repository of payment sessions. Customer reads are scoped to the owning account; webhook updates are tracked.</summary>
public sealed class PaymentSessionRepository(SparkDbContext db) : IPaymentSessionRepository, IApplicationService
{
    public Task<PaymentSession?> FindAsync(Guid accountId, Guid id, CancellationToken ct = default) =>
        db.Set<PaymentSession>().AsNoTracking().FirstOrDefaultAsync(s => s.Id == id && s.AccountId == accountId, ct);

    public Task<PaymentSession?> FindByProviderSessionAsync(string providerSessionId, CancellationToken ct = default) =>
        db.Set<PaymentSession>().FirstOrDefaultAsync(s => s.ProviderSessionId == providerSessionId, ct);

    public async Task AddAsync(PaymentSession session, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        db.Set<PaymentSession>().Add(session);
        await db.SaveChangesAsync(ct);
    }

    public async Task SaveAsync(PaymentSession session, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        await db.SaveChangesAsync(ct);
    }
}
