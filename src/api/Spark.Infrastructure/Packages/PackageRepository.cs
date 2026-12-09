using Microsoft.EntityFrameworkCore;
using Spark.Application;
using Spark.Application.Catalog;
using Spark.Application.Packages;
using Spark.Domain.Packages;
using Spark.Infrastructure.Persistence;

namespace Spark.Infrastructure.Packages;

/// <summary>EF Core package repository; registered by the IApplicationService scan of Infrastructure.</summary>
public sealed class PackageRepository(SparkDbContext db) : IPackageRepository, IApplicationService
{
    private IQueryable<Package> Full => db.Set<Package>()
        .Include(p => p.Parts).ThenInclude(x => x.Scopes).ThenInclude(s => s.Items)
        .Include(p => p.Prices)
        .AsSplitQuery();

    public async Task<IReadOnlyList<Package>> ListAsync(CancellationToken ct = default) =>
        await db.Set<Package>().AsNoTracking().ToListAsync(ct);

    public Task<Package?> FindAsync(Guid id, CancellationToken ct = default) => Full.FirstOrDefaultAsync(p => p.Id == id, ct);

    public async Task<IReadOnlyList<Package>> ListPublishedAsync(CancellationToken ct = default) =>
        await Full.AsNoTracking().Where(p => p.Status == PackageStatus.Published).ToListAsync(ct);

    public async Task AddAsync(Package package, PackageAuditEntry audit, CancellationToken ct = default)
    {
        db.Set<Package>().Add(package);
        db.Set<PackageAuditEntry>().Add(audit);
        await db.SaveChangesAsync(ct);
    }

    public async Task SaveAsync(Package package, PackageAuditEntry audit, CancellationToken ct = default)
    {
        if (db.Entry(package).State == EntityState.Detached) db.Set<Package>().Update(package);
        db.Set<PackageAuditEntry>().Add(audit);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<PackageRef>> PublishedUsingItemAsync(Guid catalogItemId, CancellationToken ct = default) =>
        (await db.Set<Package>().AsNoTracking()
            .Where(p => p.Status == PackageStatus.Published && p.Parts.Any(x => x.Scopes.Any(s => s.Items.Any(i => i.CatalogItemId == catalogItemId))))
            .Select(p => new { p.Id, p.Name }).ToListAsync(ct))
        .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Select(p => new PackageRef(p.Id, p.Name)).ToList();

    public async Task<IReadOnlyList<PackageRef>> PublishedUsingScopeAsync(Guid roomTypeOrAreaId, CancellationToken ct = default) =>
        (await db.Set<Package>().AsNoTracking()
            .Where(p => p.Status == PackageStatus.Published && p.Parts.Any(x => x.Scopes.Any(s => s.RefId == roomTypeOrAreaId)))
            .Select(p => new { p.Id, p.Name }).ToListAsync(ct))
        .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Select(p => new PackageRef(p.Id, p.Name)).ToList();
}
