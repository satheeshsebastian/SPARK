namespace Spark.Domain.Catalog;

/// <summary>Join row: the add-on is allowed on this package (AC-018).</summary>
public sealed class AddOnPackage
{
    private AddOnPackage() { }

    public Guid Id { get; private set; }
    public Guid AddOnId { get; private set; }
    public Guid PackageId { get; private set; }

    internal static AddOnPackage For(Guid addOnId, Guid packageId) => new() { Id = Guid.NewGuid(), AddOnId = addOnId, PackageId = packageId };
}

/// <summary>An optional catalog item sold on top of a package, with a price (minor units), a maximum quantity and the packages where it is allowed (AC-018).</summary>
public sealed class AddOn
{
    public const int MaxQuantityLimit = 99;
    public const long MaxPriceMinor = 10_000_000;
    public const int MaxPackages = 200;

    private readonly List<AddOnPackage> _packages = [];

    private AddOn() { }

    public Guid Id { get; private set; }
    public Guid CatalogItemId { get; private set; }
    /// <summary>Price in minor currency units (cents).</summary>
    public long Price { get; private set; }
    public int MaxQuantity { get; private set; }
    public bool Active { get; private set; } = true;
    public int Version { get; private set; }
    public IReadOnlyList<AddOnPackage> Packages => _packages;

    public IReadOnlyList<Guid> PackageIds => _packages.Select(p => p.PackageId).OrderBy(g => g).ToList();

    /// <summary>Validates the editable fields; messages keyed by field name, empty when valid.</summary>
    public static IReadOnlyDictionary<string, string> Validate(Guid? catalogItemId, long? price, int? maxQuantity, IReadOnlyList<Guid>? packageIds)
    {
        var e = new Dictionary<string, string>();
        if (catalogItemId is null || catalogItemId == Guid.Empty) e["catalogItemId"] = "Choose a catalog item.";
        if (price is null or <= 0 || price > MaxPriceMinor) e["price"] = "Price must be greater than zero (in cents).";
        if (maxQuantity is null or < 1 || maxQuantity > MaxQuantityLimit) e["maxQuantity"] = $"Maximum quantity must be between 1 and {MaxQuantityLimit}.";
        if (packageIds is { Count: > MaxPackages }) e["packageIds"] = $"At most {MaxPackages} packages.";
        else if (packageIds is not null && packageIds.Any(g => g == Guid.Empty)) e["packageIds"] = "Package ids must be valid.";
        return e;
    }

    public static AddOn Create(Guid catalogItemId, long price, int maxQuantity, IEnumerable<Guid> packageIds)
    {
        var a = new AddOn { Id = Guid.NewGuid(), CatalogItemId = catalogItemId };
        a.Apply(price, maxQuantity, packageIds, true);
        return a;
    }

    public void Update(long price, int maxQuantity, IEnumerable<Guid> packageIds, bool active) => Apply(price, maxQuantity, packageIds, active);

    private void Apply(long price, int maxQuantity, IEnumerable<Guid> packageIds, bool active)
    {
        var wanted = packageIds.Distinct().ToList();
        var errors = Validate(CatalogItemId, price, maxQuantity, wanted);
        if (errors.Count > 0) throw new ArgumentException(string.Join(" ", errors.Values));
        Price = price;
        MaxQuantity = maxQuantity;
        Active = active;
        _packages.RemoveAll(p => !wanted.Contains(p.PackageId));
        foreach (var id in wanted.Where(id => _packages.All(p => p.PackageId != id))) _packages.Add(AddOnPackage.For(Id, id));
        Version++;
    }

    /// <summary>True when the add-on is active and allowed for the package (it is offered only there).</summary>
    public bool IsAllowedFor(Guid packageId) => Active && _packages.Any(p => p.PackageId == packageId);
}
