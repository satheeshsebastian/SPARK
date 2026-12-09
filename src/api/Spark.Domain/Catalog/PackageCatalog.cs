using Spark.Domain.AdminCatalog;
using Spark.Domain.Packages;

namespace Spark.Domain.Catalog;

/// <summary>Which part of a package the customer is browsing (contract query <c>scope</c>).</summary>
public enum CatalogScope { Both = 0, Interior = 1, Exterior = 2 }

/// <summary>Customer filters of the catalog and the gallery (AC-029). Every value is optional; text values are matched case-insensitively.</summary>
public sealed record PackageCatalogFilter(
    string? Collection = null, string? Season = null, string? RoomType = null, string? ExteriorArea = null, string? Style = null,
    CatalogScope Scope = CatalogScope.Both);

/// <summary>Starting price per part in minor units (cents); null when that part has no price in force.</summary>
public sealed record FromPrice(long? Interior, long? Exterior);

/// <summary>A published, bookable package as listed in the catalog and the gallery (AC-028).</summary>
public sealed record PackageCatalogEntry(
    Guid Id, string Name, string Collection, string? ImageUrl, string? AltText, string Summary, FromPrice FromPrice, int DefaultRooms,
    IReadOnlyList<string> Tiers, IReadOnlyList<string> RoomTypes, IReadOnlyList<string> ExteriorAreas,
    IReadOnlyList<string> InteriorItems, IReadOnlyList<string> ExteriorItems);

/// <summary>Tier names, descriptions and quality rules shown on the detail view.</summary>
public sealed record CatalogTier(Guid Id, string Code, string Name, string? Description, string? QualityRules);

/// <summary>One tier's quantity and quality note of an item.</summary>
public sealed record CatalogTierContent(Guid TierId, int Quantity, string? QualityNote);

/// <summary>An item of a scope with its contents per tier.</summary>
public sealed record CatalogItemContent(Guid CatalogItemId, string Name, string Unit, IReadOnlyList<CatalogTierContent> PerTier);

/// <summary>A room type or exterior area of a part with its items.</summary>
public sealed record CatalogScopeContent(Guid RefId, string Name, bool Optional, long? OptionalPrice, IReadOnlyList<CatalogItemContent> Items);

/// <summary>Part price of one tier in force today; the extra-room price applies to the Interior part only.</summary>
public sealed record CatalogPartPrice(Guid TierId, long BasePrice, long? ExtraRoomPrice);

/// <summary>One part (Interior or Exterior) of a package with scopes, items per tier and prices per tier.</summary>
public sealed record CatalogPart(string Kind, IReadOnlyList<CatalogScopeContent> Scopes, IReadOnlyList<CatalogPartPrice> Prices);

/// <summary>An add-on allowed on the package.</summary>
public sealed record CatalogAddOn(Guid Id, Guid CatalogItemId, string Name, long Price, int MaxQuantity);

/// <summary>Full package detail for the customer (AC-030, AC-031); every tier is included so the view can switch without a reload.</summary>
public sealed record PackageCatalogDetail(
    Guid Id, string Name, string Collection, string? Description, string? ImageUrl, string? AltText, int DefaultRooms, int MaxRooms, int ConfigVersion,
    DateOnly BookingOpens, DateOnly BookingCloses, IReadOnlyList<CatalogTier> Tiers, IReadOnlyList<CatalogPart> Parts,
    IReadOnlyList<CatalogAddOn> AddOns, IReadOnlyList<string> Restrictions);

/// <summary>Pure catalog rules: what is bookable today and how filters match.</summary>
public static class PackageCatalogRules
{
    /// <summary>A package is shown and bookable only when published and its season window is open today (inclusive).</summary>
    public static bool IsBookable(Package package, Season? window, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(package);
        return package.IsOrderable && window is not null && window.Collection == package.Collection
            && window.AvailabilityOn(today) == SeasonAvailability.Open;
    }

    /// <summary>Lowest base price in force for the part over the tiers, or null when no tier is priced.</summary>
    public static long? StartingPrice(Package package, PackagePartKind part, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(package);
        var prices = package.Prices.Select(p => p.TierId).Distinct()
            .Select(t => package.PriceAt(part, t, at)).Where(p => p is not null).Select(p => p!.BasePrice).ToList();
        return prices.Count == 0 ? null : prices.Min();
    }

    /// <summary>True when the text equals the name or the id (case-insensitive), or the filter is empty.</summary>
    public static bool MatchesRef(string? filter, Guid id, string name) =>
        string.IsNullOrWhiteSpace(filter)
        || string.Equals(filter.Trim(), name, StringComparison.OrdinalIgnoreCase)
        || string.Equals(filter.Trim(), id.ToString(), StringComparison.OrdinalIgnoreCase);

    /// <summary>Style is matched against the package name, description and collection (packages carry no separate style field).</summary>
    public static bool MatchesStyle(string? style, Package package)
    {
        ArgumentNullException.ThrowIfNull(package);
        if (string.IsNullOrWhiteSpace(style)) return true;
        var s = style.Trim();
        return package.Name.Contains(s, StringComparison.OrdinalIgnoreCase)
            || (package.Description?.Contains(s, StringComparison.OrdinalIgnoreCase) ?? false)
            || package.Collection.Contains(s, StringComparison.OrdinalIgnoreCase);
    }
}
