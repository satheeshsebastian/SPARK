using Spark.Application.AdminCatalog;
using Spark.Domain.AdminCatalog;
using Spark.Domain.Catalog;
using Spark.Domain.Packages;

namespace Spark.Application.Catalog;

/// <summary>Customer-facing, read-only catalog queries (UC-006; AC-028..AC-031). Anonymous: only published packages inside an open booking window.</summary>
public interface IPackageCatalogService
{
    /// <summary>Published, bookable packages that match the filter, ordered by collection then name.</summary>
    Task<IReadOnlyList<PackageCatalogEntry>> ListAsync(PackageCatalogFilter filter, CancellationToken ct = default);

    /// <summary>Full detail of a bookable package; null for unknown, draft, retired or out-of-window packages.</summary>
    Task<PackageCatalogDetail?> GetAsync(Guid id, CancellationToken ct = default);
}

/// <summary>A published package together with the season window that makes it bookable today.</summary>
public sealed record BookablePackage(Package Package, Season Window);

/// <summary>Read-model queries of the catalog: published packages whose season booking window is open (AC-028).</summary>
public interface IPackageCatalogRepository
{
    /// <summary>Published packages with full contents whose season window (same collection) is open on <paramref name="today"/>.</summary>
    Task<IReadOnlyList<BookablePackage>> ListBookableAsync(DateOnly today, CancellationToken ct = default);

    /// <summary>The package when it is published and its window is open on <paramref name="today"/>; otherwise null.</summary>
    Task<BookablePackage?> FindBookableAsync(Guid id, DateOnly today, CancellationToken ct = default);
}

/// <summary>Builds the catalog read models from bookable packages (US-009, US-010) and tiers, areas and add-ons (US-008).</summary>
public sealed class PackageCatalogService : IPackageCatalogService, IApplicationService
{
    private static readonly string[] CollectionOrder = ["Fall", "Spring", "Christmas", "Summer"];

    private readonly IPackageCatalogRepository _catalog;
    private readonly ITierRepository _config;
    private readonly ICatalogItemRepository _items;
    private readonly TimeProvider _time;

    public PackageCatalogService(IPackageCatalogRepository catalog, ITierRepository config,
        ICatalogItemRepository items, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(items);
        _catalog = catalog;
        _config = config;
        _items = items;
        _time = time ?? TimeProvider.System;
    }

    public async Task<IReadOnlyList<PackageCatalogEntry>> ListAsync(PackageCatalogFilter filter, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var now = _time.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var tiers = (await _config.ListTiersAsync(ct)).OrderBy(t => t.SortOrder).ToList();
        var rooms = (await _config.ListRoomTypesAsync(AreaKind.Interior, ct)).ToDictionary(r => r.Id);
        var areas = (await _config.ListRoomTypesAsync(AreaKind.Exterior, ct)).ToDictionary(r => r.Id);
        var itemNames = new Dictionary<Guid, string>();

        var result = new List<PackageCatalogEntry>();
        foreach (var (p, _) in await _catalog.ListBookableAsync(today, ct))
        {
            if (!Matches(filter, p, rooms, areas)) continue;
            var interior = p.Part(PackagePartKind.Interior);
            var exterior = p.Part(PackagePartKind.Exterior);
            result.Add(new PackageCatalogEntry(
                p.Id, p.Name, p.Collection, p.ImageUrl, p.ImageAlt, p.Description ?? "",
                new FromPrice(PackageCatalogRules.StartingPrice(p, PackagePartKind.Interior, now), PackageCatalogRules.StartingPrice(p, PackagePartKind.Exterior, now)),
                p.DefaultRooms, tiers.Select(t => t.Name).ToList(),
                Names(interior, rooms), Names(exterior, areas),
                await ItemNamesAsync(interior, itemNames, ct), await ItemNamesAsync(exterior, itemNames, ct)));
        }
        return result.OrderBy(e => OrderOf(e.Collection)).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public async Task<PackageCatalogDetail?> GetAsync(Guid id, CancellationToken ct = default)
    {
        var now = _time.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        if (await _catalog.FindBookableAsync(id, today, ct) is not { } bookable) return null;
        var (package, window) = bookable;
        var tiers = (await _config.ListTiersAsync(ct)).OrderBy(t => t.SortOrder).ToList();
        var rooms = (await _config.ListRoomTypesAsync(AreaKind.Interior, ct)).ToDictionary(r => r.Id);
        var areas = (await _config.ListRoomTypesAsync(AreaKind.Exterior, ct)).ToDictionary(r => r.Id);
        var items = new Dictionary<Guid, CatalogItem?>();

        var parts = new List<CatalogPart>();
        foreach (var kind in new[] { PackagePartKind.Interior, PackagePartKind.Exterior })
        {
            var part = package.Part(kind);
            var names = kind == PackagePartKind.Interior ? rooms : areas;
            var scopes = new List<CatalogScopeContent>();
            foreach (var s in part.Scopes)
            {
                var contents = new List<CatalogItemContent>();
                foreach (var group in s.Items.GroupBy(i => i.CatalogItemId))
                {
                    if (!items.TryGetValue(group.Key, out var item)) items[group.Key] = item = await _items.FindAsync(group.Key, ct);
                    contents.Add(new CatalogItemContent(group.Key, item?.Name ?? "Item", item?.Unit ?? "",
                        group.Select(g => new CatalogTierContent(g.TierId, g.Quantity, g.QualityNote)).ToList()));
                }
                scopes.Add(new CatalogScopeContent(s.RefId, names.TryGetValue(s.RefId, out var r) ? r.Name : "Area", s.Optional, s.OptionalPrice, contents));
            }
            var prices = tiers.Select(t => package.PriceAt(kind, t.Id, now)).Where(p => p is not null)
                .Select(p => new CatalogPartPrice(p!.TierId, p.BasePrice, p.ExtraRoomPrice)).ToList();
            parts.Add(new CatalogPart(kind == PackagePartKind.Interior ? "INTERIOR" : "EXTERIOR", scopes, prices));
        }

        var addOns = new List<CatalogAddOn>();
        foreach (var a in await _config.AddOnsAllowedForPackageAsync(package.Id, ct))
        {
            if (!items.TryGetValue(a.CatalogItemId, out var item)) items[a.CatalogItemId] = item = await _items.FindAsync(a.CatalogItemId, ct);
            addOns.Add(new CatalogAddOn(a.Id, a.CatalogItemId, item?.Name ?? "Add-on", a.Price, a.MaxQuantity));
        }

        var restrictions = new List<string>
        {
            $"Interior covers {package.DefaultRooms} rooms by default; at most {package.MaxRooms} rooms per order.",
            $"Booking is open from {window.BookingOpens:yyyy-MM-dd} to {window.BookingCloses:yyyy-MM-dd}; service runs {window.ServiceStart:yyyy-MM-dd} to {window.ServiceEnd:yyyy-MM-dd}.",
        };
        foreach (var s in package.Part(PackagePartKind.Exterior).Scopes.Where(s => s.Optional))
            restrictions.Add($"{(areas.TryGetValue(s.RefId, out var r) ? r.Name : "Area")} is an optional exterior area priced separately.");

        return new PackageCatalogDetail(package.Id, package.Name, package.Collection, package.Description, package.ImageUrl, package.ImageAlt,
            package.DefaultRooms, package.MaxRooms, package.Version, window.BookingOpens, window.BookingCloses,
            tiers.Select(t => new CatalogTier(t.Id, t.Code, t.Name, t.Description, t.QualityRules)).ToList(), parts, addOns, restrictions);
    }

    private static int OrderOf(string collection)
    {
        var i = Array.IndexOf(CollectionOrder, collection);
        return i < 0 ? CollectionOrder.Length : i;
    }

    private static bool Matches(PackageCatalogFilter f, Package p, Dictionary<Guid, RoomType> rooms, Dictionary<Guid, RoomType> areas)
    {
        if (!string.IsNullOrWhiteSpace(f.Collection) && !string.Equals(f.Collection.Trim(), p.Collection, StringComparison.OrdinalIgnoreCase)) return false;
        if (!string.IsNullOrWhiteSpace(f.Season) && !string.Equals(f.Season.Trim(), p.Collection, StringComparison.OrdinalIgnoreCase)) return false;
        var interior = p.Part(PackagePartKind.Interior);
        var exterior = p.Part(PackagePartKind.Exterior);
        if (!string.IsNullOrWhiteSpace(f.RoomType)
            && !interior.Scopes.Any(s => rooms.TryGetValue(s.RefId, out var r) && PackageCatalogRules.MatchesRef(f.RoomType, r.Id, r.Name))) return false;
        if (!string.IsNullOrWhiteSpace(f.ExteriorArea)
            && !exterior.Scopes.Any(s => areas.TryGetValue(s.RefId, out var r) && PackageCatalogRules.MatchesRef(f.ExteriorArea, r.Id, r.Name))) return false;
        if (f.Scope == CatalogScope.Interior && interior.Scopes.Count == 0) return false;
        if (f.Scope == CatalogScope.Exterior && exterior.Scopes.Count == 0) return false;
        return PackageCatalogRules.MatchesStyle(f.Style, p);
    }

    private static IReadOnlyList<string> Names(PackagePart part, Dictionary<Guid, RoomType> names) =>
        part.Scopes.Select(s => names.TryGetValue(s.RefId, out var r) ? r.Name : "").Where(n => n.Length > 0).ToList();

    private async Task<IReadOnlyList<string>> ItemNamesAsync(PackagePart part, Dictionary<Guid, string> cache, CancellationToken ct)
    {
        var result = new List<string>();
        foreach (var id in part.Scopes.SelectMany(s => s.Items).Select(i => i.CatalogItemId).Distinct())
        {
            if (!cache.TryGetValue(id, out var name)) cache[id] = name = (await _items.FindAsync(id, ct))?.Name ?? "";
            if (name.Length > 0 && !result.Contains(name)) result.Add(name);
        }
        return result;
    }
}
