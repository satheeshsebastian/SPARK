namespace Spark.Domain.Packages;

/// <summary>The two parts every package has (Q19): the interior (rooms) and the exterior (areas).</summary>
public enum PackagePartKind { Interior = 0, Exterior = 1 }

/// <summary>Quantity and quality note of one catalog item for one tier (AC-021).</summary>
public sealed record TierContentDraft(Guid TierId, int Quantity, string? QualityNote);

/// <summary>One catalog item inside a scope with its per-tier contents.</summary>
public sealed record ItemDraft(Guid CatalogItemId, IReadOnlyList<TierContentDraft> PerTier);

/// <summary>One room type (interior) or exterior area (exterior) of a part, with its items; areas may be optional with their own price (AC-023).</summary>
public sealed record ScopeDraft(Guid RefId, bool Optional, long? OptionalPrice, IReadOnlyList<ItemDraft> Items);

/// <summary>A part of a package. Replacing a part replaces all its scopes and items.</summary>
public sealed class PackagePart
{
    public const int MaxScopes = 30;

    private readonly List<PackageScope> _scopes = [];

    private PackagePart() { }

    public Guid Id { get; private set; }
    public Guid PackageId { get; private set; }
    public PackagePartKind Kind { get; private set; }
    public IReadOnlyList<PackageScope> Scopes => _scopes;

    internal static PackagePart For(Guid packageId, PackagePartKind kind) => new() { Id = Guid.NewGuid(), PackageId = packageId, Kind = kind };

    /// <summary>Validates a part body; messages keyed by a path such as <c>scopes[0].items[1].perTier[2].quantity</c>.</summary>
    public static IReadOnlyDictionary<string, string> Validate(PackagePartKind kind, IReadOnlyList<ScopeDraft>? scopes)
    {
        var e = new Dictionary<string, string>();
        if (scopes is null) { e["scopes"] = "Scopes are required."; return e; }
        if (scopes.Count > MaxScopes) e["scopes"] = $"At most {MaxScopes} scopes.";
        else if (scopes.Select(s => s.RefId).Distinct().Count() != scopes.Count) e["scopes"] = "Each room type or area may appear only once.";
        for (var i = 0; i < scopes.Count; i++)
        {
            var s = scopes[i];
            var p = $"scopes[{i}]";
            if (s.RefId == Guid.Empty) e[$"{p}.refId"] = kind == PackagePartKind.Interior ? "Choose a room type." : "Choose an area.";
            if (kind == PackagePartKind.Interior && (s.Optional || s.OptionalPrice is not null))
                e[$"{p}.optional"] = "Only exterior areas can be optional.";
            else if (s.Optional && (s.OptionalPrice is null || s.OptionalPrice <= 0)) e[$"{p}.optionalPrice"] = "An optional area needs a price greater than zero.";
            else if (!s.Optional && s.OptionalPrice is not null) e[$"{p}.optionalPrice"] = "Only optional areas have their own price.";
            else if (s.OptionalPrice > Package.MaxPriceMinor) e[$"{p}.optionalPrice"] = "Price is too high.";
            if (s.Items is null) { e[$"{p}.items"] = "Items are required."; continue; }
            if (s.Items.Select(x => x.CatalogItemId).Distinct().Count() != s.Items.Count) e[$"{p}.items"] = "Each catalog item may appear only once per scope.";
            for (var j = 0; j < s.Items.Count; j++)
            {
                var it = s.Items[j];
                var ip = $"{p}.items[{j}]";
                if (it.CatalogItemId == Guid.Empty) e[$"{ip}.catalogItemId"] = "Choose a catalog item.";
                if (it.PerTier is null || it.PerTier.Count == 0) { e[$"{ip}.perTier"] = "Add a quantity for at least one tier."; continue; }
                if (it.PerTier.Select(t => t.TierId).Distinct().Count() != it.PerTier.Count) e[$"{ip}.perTier"] = "Each tier may appear only once.";
                for (var k = 0; k < it.PerTier.Count; k++)
                {
                    var t = it.PerTier[k];
                    var tp = $"{ip}.perTier[{k}]";
                    if (t.TierId == Guid.Empty) e[$"{tp}.tierId"] = "Choose a tier.";
                    if (t.Quantity < 1 || t.Quantity > PackageItem.MaxQuantity) e[$"{tp}.quantity"] = $"Quantity must be between 1 and {PackageItem.MaxQuantity}.";
                    if (t.QualityNote is { Length: > PackageItem.MaxNoteLength }) e[$"{tp}.qualityNote"] = $"Quality note must be at most {PackageItem.MaxNoteLength} characters.";
                }
            }
        }
        return e;
    }

    internal void Replace(IReadOnlyList<ScopeDraft> scopes)
    {
        var errors = Validate(Kind, scopes);
        if (errors.Count > 0) throw new ArgumentException(string.Join(" ", errors.Values));
        _scopes.Clear();
        foreach (var s in scopes) _scopes.Add(PackageScope.For(Id, s));
    }

    /// <summary>True when at least one item has contents for the tier.</summary>
    public bool HasItemsForTier(Guid tierId) => _scopes.Any(s => s.Items.Any(i => i.TierId == tierId));
}
