using Microsoft.EntityFrameworkCore;
using Spark.Application;
using Spark.Application.Catalog;
using Spark.Domain.Catalog;
using Spark.Infrastructure.Persistence;

namespace Spark.Infrastructure.Catalog;

/// <summary>EF Core repository for tiers, room types, exterior areas and add-ons; registered by the IApplicationService scan of Infrastructure.</summary>
public sealed class TierRepository(SparkDbContext db) : ITierRepository, IApplicationService
{
    public async Task<IReadOnlyList<Tier>> ListTiersAsync(CancellationToken ct = default) =>
        (await db.Set<Tier>().AsNoTracking().ToListAsync(ct)).OrderBy(t => t.SortOrder).ToList();

    public Task<Tier?> FindTierAsync(Guid id, CancellationToken ct = default) => db.Set<Tier>().FirstOrDefaultAsync(t => t.Id == id, ct);

    public async Task AddTiersAsync(IReadOnlyList<(Tier Tier, CatalogConfigAuditEntry Audit)> tiers, CancellationToken ct = default)
    {
        foreach (var (tier, audit) in tiers)
        {
            db.Set<Tier>().Add(tier);
            db.Set<CatalogConfigAuditEntry>().Add(audit);
        }
        await db.SaveChangesAsync(ct);
    }

    public async Task SaveTierAsync(Tier tier, CatalogConfigAuditEntry audit, CancellationToken ct = default)
    {
        if (db.Entry(tier).State == EntityState.Detached) db.Set<Tier>().Update(tier);
        db.Set<CatalogConfigAuditEntry>().Add(audit);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<RoomType>> ListRoomTypesAsync(AreaKind kind, CancellationToken ct = default) =>
        (await db.Set<RoomType>().AsNoTracking().Where(r => r.Kind == kind).ToListAsync(ct)).OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();

    public Task<RoomType?> FindRoomTypeAsync(Guid id, AreaKind kind, CancellationToken ct = default) =>
        db.Set<RoomType>().FirstOrDefaultAsync(r => r.Id == id && r.Kind == kind, ct);

    public async Task<bool> RoomTypeNameExistsAsync(AreaKind kind, string name, Guid? exceptId, CancellationToken ct = default)
    {
        // Compared in memory and case-insensitively; the set is a handful of rows per kind.
        var names = await db.Set<RoomType>().AsNoTracking().Where(r => r.Kind == kind && r.Id != exceptId).Select(r => r.Name).ToListAsync(ct);
        return names.Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
    }

    public async Task AddRoomTypeAsync(RoomType roomType, CatalogConfigAuditEntry audit, CancellationToken ct = default)
    {
        db.Set<RoomType>().Add(roomType);
        db.Set<CatalogConfigAuditEntry>().Add(audit);
        await db.SaveChangesAsync(ct);
    }

    public async Task SaveRoomTypeAsync(RoomType roomType, CatalogConfigAuditEntry audit, CancellationToken ct = default)
    {
        if (db.Entry(roomType).State == EntityState.Detached) db.Set<RoomType>().Update(roomType);
        db.Set<CatalogConfigAuditEntry>().Add(audit);
        await db.SaveChangesAsync(ct);
    }

    // Packages (US-009) do not exist yet, so nothing can use a room type. US-009 supplies the real lookup over published package scopes.
    public Task<IReadOnlyList<PackageRef>> PublishedPackagesUsingRoomTypeAsync(Guid roomTypeId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<PackageRef>>([]);

    public async Task<IReadOnlyList<AddOn>> ListAddOnsAsync(CancellationToken ct = default) =>
        await db.Set<AddOn>().AsNoTracking().Include(a => a.Packages).OrderBy(a => a.CatalogItemId).ToListAsync(ct);

    public Task<AddOn?> FindAddOnAsync(Guid id, CancellationToken ct = default) =>
        db.Set<AddOn>().Include(a => a.Packages).FirstOrDefaultAsync(a => a.Id == id, ct);

    public Task<CatalogItem?> FindCatalogItemAsync(Guid id, CancellationToken ct = default) =>
        db.Set<CatalogItem>().AsNoTracking().FirstOrDefaultAsync(i => i.Id == id, ct);

    public Task<bool> AddOnExistsForItemAsync(Guid catalogItemId, Guid? exceptId, CancellationToken ct = default) =>
        db.Set<AddOn>().AnyAsync(a => a.CatalogItemId == catalogItemId && a.Id != exceptId, ct);

    public async Task AddAddOnAsync(AddOn addOn, CatalogConfigAuditEntry audit, CancellationToken ct = default)
    {
        db.Set<AddOn>().Add(addOn);
        db.Set<CatalogConfigAuditEntry>().Add(audit);
        await db.SaveChangesAsync(ct);
    }

    public async Task SaveAddOnAsync(AddOn addOn, CatalogConfigAuditEntry audit, CancellationToken ct = default)
    {
        if (db.Entry(addOn).State == EntityState.Detached) db.Set<AddOn>().Update(addOn);
        db.Set<CatalogConfigAuditEntry>().Add(audit);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<AddOn>> AddOnsAllowedForPackageAsync(Guid packageId, CancellationToken ct = default) =>
        await db.Set<AddOn>().AsNoTracking().Include(a => a.Packages)
            .Where(a => a.Active && a.Packages.Any(p => p.PackageId == packageId)).ToListAsync(ct);
}
