using Microsoft.EntityFrameworkCore;
using Spark.Application;
using Spark.Application.Pricing;
using Spark.Domain.Pricing;
using Spark.Infrastructure.Persistence;

namespace Spark.Infrastructure.Pricing;

/// <summary>EF Core quote repository; reads are scoped to the owning account. Registered by the IApplicationService scan.</summary>
public sealed class QuoteCalculatorRepository(SparkDbContext db) : IQuoteCalculatorRepository, IApplicationService
{
    public async Task AddAsync(PackageQuote quote, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(quote);
        db.Set<PackageQuote>().Add(quote);
        await db.SaveChangesAsync(ct);
    }

    public Task<PackageQuote?> FindAsync(Guid accountId, string quoteId, CancellationToken ct = default) =>
        db.Set<PackageQuote>().AsNoTracking().FirstOrDefaultAsync(q => q.AccountId == accountId && q.Id == quoteId, ct);
}
