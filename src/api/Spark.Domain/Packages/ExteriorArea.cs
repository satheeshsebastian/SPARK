namespace Spark.Domain.Packages;

/// <summary>
/// A scope of a package part: a room type of the Interior part or an exterior area (entryway, porch, yard) of the Exterior part, with its
/// included items per tier. An exterior area may be optional with its own price in minor units (AC-023).
/// </summary>
public sealed class PackageScope
{
    private readonly List<PackageItem> _items = [];

    private PackageScope() { }

    public Guid Id { get; private set; }
    public Guid PartId { get; private set; }
    /// <summary>The room type id (Interior) or exterior area id (Exterior) from the catalog (US-008).</summary>
    public Guid RefId { get; private set; }
    public bool Optional { get; private set; }
    public long? OptionalPrice { get; private set; }
    public IReadOnlyList<PackageItem> Items => _items;

    internal static PackageScope For(Guid partId, ScopeDraft d)
    {
        var s = new PackageScope { Id = Guid.NewGuid(), PartId = partId, RefId = d.RefId, Optional = d.Optional, OptionalPrice = d.Optional ? d.OptionalPrice : null };
        foreach (var item in d.Items)
            foreach (var t in item.PerTier)
                s._items.Add(PackageItem.For(s.Id, item.CatalogItemId, t));
        return s;
    }
}
