using Microsoft.EntityFrameworkCore;
using Spark.Application;
using Spark.Application.Customers;
using Spark.Domain.Customers;
using Spark.Infrastructure.Persistence;

namespace Spark.Infrastructure.Customers;

/// <summary>EF Core repository; lookups are keyed by the owning account id.</summary>
public sealed class PreferenceRepository(SparkDbContext db) : IPreferenceRepository, IApplicationService
{
    /// <inheritdoc />
    public Task<Preference?> FindAsync(Guid accountId, CancellationToken ct = default) =>
        db.Set<Preference>().FirstOrDefaultAsync(p => p.AccountId == accountId, ct);

    /// <inheritdoc />
    public async Task SaveAsync(Preference preference, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(preference);
        if (db.Entry(preference).State == EntityState.Detached) db.Set<Preference>().Add(preference);
        await db.SaveChangesAsync(ct);
    }
}
