using Microsoft.EntityFrameworkCore;
using Spark.Application;
using Spark.Application.Locations;
using Spark.Domain.Locations;
using Spark.Infrastructure.Persistence;

namespace Spark.Infrastructure.Locations;

/// <summary>EF Core location repository; registered by the IApplicationService scan of Infrastructure.</summary>
public sealed class LocationRepository(SparkDbContext db) : ILocationRepository, IApplicationService
{
    public async Task<IReadOnlyList<Location>> ListAsync(CancellationToken ct = default) =>
        (await db.Set<Location>().ToListAsync(ct)).OrderBy(l => l.Name, StringComparer.OrdinalIgnoreCase).ToList();

    public Task<Location?> FindAsync(Guid id, CancellationToken ct = default) =>
        db.Set<Location>().FirstOrDefaultAsync(l => l.Id == id, ct);

    public async Task AddAsync(Location location, CancellationToken ct = default)
    {
        db.Set<Location>().Add(location);
        await db.SaveChangesAsync(ct);
    }

    public async Task SaveAsync(Location location, CancellationToken ct = default)
    {
        if (db.Entry(location).State == EntityState.Detached) db.Set<Location>().Update(location);
        await db.SaveChangesAsync(ct);
    }
}
