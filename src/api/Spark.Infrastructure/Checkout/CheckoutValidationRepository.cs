using Microsoft.EntityFrameworkCore;
using Spark.Application;
using Spark.Application.Checkout;
using Spark.Domain.Checkout;
using Spark.Infrastructure.Persistence;

namespace Spark.Infrastructure.Checkout;

/// <summary>EF Core repository of checkout validations, always scoped to the owning account.</summary>
public sealed class CheckoutValidationRepository(SparkDbContext db) : ICheckoutValidationRepository, IApplicationService
{
    public Task<CheckoutValidation?> FindAsync(Guid accountId, Guid id, CancellationToken ct = default) =>
        db.Set<CheckoutValidation>().AsNoTracking().FirstOrDefaultAsync(v => v.Id == id && v.AccountId == accountId, ct);

    public async Task AddAsync(CheckoutValidation validation, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(validation);
        db.Set<CheckoutValidation>().Add(validation);
        await db.SaveChangesAsync(ct);
    }
}
