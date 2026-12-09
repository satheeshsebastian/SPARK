using Microsoft.EntityFrameworkCore;
using Spark.Application;
using Spark.Application.Catalog;
using Spark.Domain.Catalog;
using Spark.Infrastructure.Persistence;

namespace Spark.Infrastructure.Catalog;

/// <summary>EF Core catalog item repository; registered by the IApplicationService scan of Infrastructure.</summary>
public sealed class CatalogItemRepository(SparkDbContext db) : ICatalogItemRepository, IApplicationService
{
    public async Task<IReadOnlyList<CatalogItem>> ListAsync(CancellationToken ct = default) =>
        (await db.Set<CatalogItem>().AsNoTracking().ToListAsync(ct)).OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList();

    public Task<CatalogItem?> FindAsync(Guid id, CancellationToken ct = default) =>
        db.Set<CatalogItem>().FirstOrDefaultAsync(i => i.Id == id, ct);

    public Task<bool> SkuExistsAsync(string normalizedSku, Guid? exceptId, CancellationToken ct = default) =>
        db.Set<CatalogItem>().AnyAsync(i => i.Sku == normalizedSku && i.Id != exceptId, ct);

    public async Task AddAsync(CatalogItem item, CatalogItemVersion version, CatalogItemAuditEntry audit, CancellationToken ct = default)
    {
        db.Set<CatalogItem>().Add(item);
        db.Set<CatalogItemVersion>().Add(version);
        db.Set<CatalogItemAuditEntry>().Add(audit);
        await db.SaveChangesAsync(ct);
    }

    public async Task SaveAsync(CatalogItem item, CatalogItemVersion version, CatalogItemAuditEntry audit, CancellationToken ct = default)
    {
        if (db.Entry(item).State == EntityState.Detached) db.Set<CatalogItem>().Update(item);
        db.Set<CatalogItemVersion>().Add(version);
        db.Set<CatalogItemAuditEntry>().Add(audit);
        await db.SaveChangesAsync(ct);
    }

    // Packages (US-008) do not exist yet, so nothing can use an item. US-008 replaces this lookup with a query over published package parts.
    public Task<IReadOnlyList<PackageRef>> PublishedPackagesUsingAsync(Guid itemId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<PackageRef>>([]);
}
