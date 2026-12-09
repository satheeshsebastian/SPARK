using System.Text.RegularExpressions;

namespace Spark.Domain.Catalog;

/// <summary>A reusable decor item (wreath, garland, lights, centerpiece; UC-030). Every change bumps <see cref="Version"/> (Q21).</summary>
public sealed partial class CatalogItem
{
    public const int MaxNameLength = 100;
    public const int MaxUnitLength = 30;
    public const int MaxDescriptionLength = 500;
    public const int MaxImageUrlLength = 500;
    public const int MaxAltLength = 200;

    /// <summary>Categories offered by the admin screen (SCR-052).</summary>
    public static readonly IReadOnlyList<string> Categories = ["Door", "Greenery", "Lighting", "Tabletop", "Seasonal"];

    private CatalogItem() { }

    public Guid Id { get; private set; }
    public string Sku { get; private set; } = "";
    public string Name { get; private set; } = "";
    public string Category { get; private set; } = "";
    public string Unit { get; private set; } = "";
    public string? Description { get; private set; }
    public string? ImageUrl { get; private set; }
    public string? ImageAlt { get; private set; }
    public bool Active { get; private set; } = true;
    public int Version { get; private set; }

    [GeneratedRegex(@"^[A-Z0-9][A-Z0-9._-]{1,39}$")]
    private static partial Regex SkuPattern();

    public static string NormalizeSku(string? sku) => (sku ?? "").Trim().ToUpperInvariant();

    /// <summary>Validates every field; messages are keyed by field name and empty when valid.</summary>
    public static IReadOnlyDictionary<string, string> Validate(
        string? sku, string? name, string? category, string? unit, string? description, string? imageUrl, string? imageAlt)
    {
        var e = new Dictionary<string, string>();
        if (!SkuPattern().IsMatch(NormalizeSku(sku))) e["sku"] = "SKU is required: 2-40 letters, digits, dots, dashes or underscores.";
        if (string.IsNullOrWhiteSpace(name)) e["name"] = "Name is required.";
        else if (name.Trim().Length > MaxNameLength) e["name"] = $"Name must be at most {MaxNameLength} characters.";
        if (category is null || !Categories.Contains(category)) e["category"] = "Choose a supported category.";
        if (string.IsNullOrWhiteSpace(unit)) e["unit"] = "Unit is required.";
        else if (unit.Trim().Length > MaxUnitLength) e["unit"] = $"Unit must be at most {MaxUnitLength} characters.";
        if (description is { Length: > MaxDescriptionLength }) e["description"] = $"Description must be at most {MaxDescriptionLength} characters.";
        var hasImage = !string.IsNullOrWhiteSpace(imageUrl);
        if (hasImage && !IsSafeImageUrl(imageUrl!.Trim())) e["imageUrl"] = "Image must be an https:// URL or a path starting with /.";
        if (hasImage && string.IsNullOrWhiteSpace(imageAlt)) e["imageAlt"] = "Alt text is required when an image is set.";
        else if (imageAlt is { Length: > MaxAltLength }) e["imageAlt"] = $"Alt text must be at most {MaxAltLength} characters.";
        return e;
    }

    private static bool IsSafeImageUrl(string url) =>
        url.Length <= MaxImageUrlLength &&
        ((url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(url, UriKind.Absolute, out _))
         || (url.StartsWith('/') && !url.StartsWith("//") && !url.Contains('\\')));

    public static CatalogItem Create(string sku, string name, string category, string unit, string? description, string? imageUrl, string? imageAlt)
    {
        var item = new CatalogItem { Id = Guid.NewGuid() };
        item.Apply(sku, name, category, unit, description, imageUrl, imageAlt, true);
        return item;
    }

    public void Update(string sku, string name, string category, string unit, string? description, string? imageUrl, string? imageAlt, bool active) =>
        Apply(sku, name, category, unit, description, imageUrl, imageAlt, active);

    private void Apply(string sku, string name, string category, string unit, string? description, string? imageUrl, string? imageAlt, bool active)
    {
        var errors = Validate(sku, name, category, unit, description, imageUrl, imageAlt);
        if (errors.Count > 0) throw new ArgumentException(string.Join(" ", errors.Values));
        Sku = NormalizeSku(sku);
        Name = name.Trim();
        Category = category;
        Unit = unit.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        var hasImage = !string.IsNullOrWhiteSpace(imageUrl);
        ImageUrl = hasImage ? imageUrl!.Trim() : null;
        ImageAlt = hasImage ? imageAlt!.Trim() : null;
        Active = active;
        Version++;
    }
}

/// <summary>Immutable snapshot of one saved version of a catalog item (confirmed orders keep their snapshot, Q21).</summary>
public sealed class CatalogItemVersion
{
    private CatalogItemVersion() { }

    public Guid Id { get; private set; }
    public Guid ItemId { get; private set; }
    public int Version { get; private set; }
    public string Sku { get; private set; } = "";
    public string Name { get; private set; } = "";
    public string Category { get; private set; } = "";
    public string Unit { get; private set; } = "";
    public string? Description { get; private set; }
    public string? ImageUrl { get; private set; }
    public string? ImageAlt { get; private set; }
    public bool Active { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static CatalogItemVersion Snapshot(CatalogItem i, DateTimeOffset at) => new()
    {
        Id = Guid.NewGuid(), ItemId = i.Id, Version = i.Version, Sku = i.Sku, Name = i.Name, Category = i.Category, Unit = i.Unit,
        Description = i.Description, ImageUrl = i.ImageUrl, ImageAlt = i.ImageAlt, Active = i.Active, CreatedAt = at,
    };
}

/// <summary>Audit entry for a catalog write: who, what, which version, when. Carries no personal data beyond the staff id.</summary>
public sealed class CatalogItemAuditEntry
{
    private CatalogItemAuditEntry() { }

    public Guid Id { get; private set; }
    public Guid ItemId { get; private set; }
    public int Version { get; private set; }
    public string Action { get; private set; } = "";
    public Guid ActorStaffId { get; private set; }
    public string Sku { get; private set; } = "";
    public DateTimeOffset At { get; private set; }

    public static CatalogItemAuditEntry Record(CatalogItem i, string action, Guid actor, DateTimeOffset at) => new()
    {
        Id = Guid.NewGuid(), ItemId = i.Id, Version = i.Version, Action = action, ActorStaffId = actor, Sku = i.Sku, At = at,
    };
}
