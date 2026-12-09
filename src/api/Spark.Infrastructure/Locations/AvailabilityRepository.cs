using Microsoft.EntityFrameworkCore;
using Spark.Application;
using Spark.Application.Locations;
using Spark.Domain.Locations;
using Spark.Infrastructure.Persistence;

namespace Spark.Infrastructure.Locations;

/// <summary>EF Core read access to capacity overrides; registered by the IApplicationService scan.</summary>
public sealed class AvailabilityRepository(SparkDbContext db) : IAvailabilityRepository, IApplicationService
{
    public async Task<IReadOnlyList<LocationDayCapacity>> ListFromAsync(Guid locationId, DateOnly from, CancellationToken ct = default) =>
        await db.Set<LocationDayCapacity>().AsNoTracking().Where(c => c.LocationId == locationId && c.Date >= from).ToListAsync(ct);
}
