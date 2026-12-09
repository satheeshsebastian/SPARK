using Microsoft.EntityFrameworkCore;
using Spark.Application;
using Spark.Application.Catalog;
using Spark.Domain.AdminCatalog;
using Spark.Domain.Catalog;
using Spark.Domain.Packages;
using Spark.Infrastructure.Persistence;

namespace Spark.Infrastructure.Catalog;

/// <summary>EF Core read-model queries of the customer catalog; registered by the IApplicationService scan of Infrastructure.</summary>
public sealed class PackageCatalogRepository(SparkDbContext db) : IPackageCatalogRepository, IApplicationService
{
    private IQueryable<Package> PublishedWithContents => db.Set<Package>()
        .Include(p => p.Parts).ThenInclude(x => x.Scopes).ThenInclude(s => s.Items)
        .Include(p => p.Prices)
        .AsSplitQuery().AsNoTracking()
        .Where(p => p.Status == PackageStatus.Published && p.SeasonWindowId != null);

    public async Task<IReadOnlyList<BookablePackage>> ListBookableAsync(DateOnly today, CancellationToken ct = default)
    {
        var packages = await PublishedWithContents.ToListAsync(ct);
        var windows = await WindowsAsync(packages.Select(p => p.SeasonWindowId!.Value).Distinct().ToList(), ct);
        return packages
            .Where(p => windows.TryGetValue(p.SeasonWindowId!.Value, out var w) && PackageCatalogRules.IsBookable(p, w, today))
            .Select(p => new BookablePackage(p, windows[p.SeasonWindowId!.Value]))
            .ToList();
    }

    public async Task<BookablePackage?> FindBookableAsync(Guid id, DateOnly today, CancellationToken ct = default)
    {
        var package = await PublishedWithContents.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (package is null) return null;
        var windowId = package.SeasonWindowId!.Value;
        var window = await db.Set<Season>().AsNoTracking().FirstOrDefaultAsync(s => s.Id == windowId, ct);
        return window is not null && PackageCatalogRules.IsBookable(package, window, today) ? new BookablePackage(package, window) : null;
    }

    private async Task<Dictionary<Guid, Season>> WindowsAsync(List<Guid> ids, CancellationToken ct) =>
        ids.Count == 0
            ? []
            : (await db.Set<Season>().AsNoTracking().Where(s => ids.Contains(s.Id)).ToListAsync(ct)).ToDictionary(s => s.Id);
}
