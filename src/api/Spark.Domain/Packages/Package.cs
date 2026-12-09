using Spark.Domain.AdminCatalog;
using Spark.Domain.Catalog;

namespace Spark.Domain.Packages;

/// <summary>Lifecycle of a package: DRAFT, then PUBLISHED (visible in the catalog), then RETIRED (hidden, never reused).</summary>
public enum PackageStatus { Draft = 0, Published = 1, Retired = 2 }

/// <summary>
/// A seasonal package (UC-031): collection, Interior and Exterior parts with items per tier, default and maximum rooms, versioned part prices,
/// image and seasonal window. Every change bumps <see cref="Version"/> (ADR-006); prices are separate versioned rows (AC-024).
/// </summary>
public sealed class Package
{
    public const int MaxNameLength = 100;
    public const int MaxDescriptionLength = 1000;
    public const int MaxImageUrlLength = 500;
    public const int MaxAltLength = 200;
    public const int MaxRoomsLimit = 50;
    public const long MaxPriceMinor = 100_000_000;

    private readonly List<PackagePart> _parts = [];
    private readonly List<PackagePartPrice> _prices = [];

    private Package() { }

    public Guid Id { get; private set; }
    public string Name { get; private set; } = "";
    public string Collection { get; private set; } = "";
    public int DefaultRooms { get; private set; }
    public int MaxRooms { get; private set; }
    public Guid? SeasonWindowId { get; private set; }
    public string? Description { get; private set; }
    public string? ImageUrl { get; private set; }
    public string? ImageAlt { get; private set; }
    public PackageStatus Status { get; private set; }
    public int Version { get; private set; }
    public IReadOnlyList<PackagePart> Parts => _parts;
    public IReadOnlyList<PackagePartPrice> Prices => _prices;

    public PackagePart Part(PackagePartKind kind) => _parts.First(p => p.Kind == kind);

    /// <summary>Validates the basics; messages keyed by field name, empty when valid.</summary>
    public static IReadOnlyDictionary<string, string> Validate(
        string? name, string? collection, int? defaultRooms, int? maxRooms, string? description, string? imageUrl, string? imageAlt)
    {
        var e = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(name)) e["name"] = "Name is required.";
        else if (name.Trim().Length > MaxNameLength) e["name"] = $"Name must be at most {MaxNameLength} characters.";
        if (collection is null || !Season.Collections.Contains(collection)) e["collection"] = "Choose Fall, Spring, Christmas or Summer.";
        if (defaultRooms is null or < 1 or > MaxRoomsLimit) e["defaultRooms"] = $"Default rooms must be between 1 and {MaxRoomsLimit}.";
        if (maxRooms is null or < 1 or > MaxRoomsLimit) e["maxRooms"] = $"Maximum rooms must be between 1 and {MaxRoomsLimit}.";
        else if (defaultRooms is not null && maxRooms < defaultRooms) e["maxRooms"] = "Maximum rooms must not be below the default room count.";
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

    /// <summary>Creates a DRAFT package with an empty Interior part and an empty Exterior part (AC-020).</summary>
    public static Package Create(string name, string collection, int defaultRooms, int maxRooms, Guid? seasonWindowId,
        string? description, string? imageUrl, string? imageAlt)
    {
        var p = new Package { Id = Guid.NewGuid(), Status = PackageStatus.Draft };
        p._parts.Add(PackagePart.For(p.Id, PackagePartKind.Interior));
        p._parts.Add(PackagePart.For(p.Id, PackagePartKind.Exterior));
        p.ApplyBasics(name, collection, defaultRooms, maxRooms, seasonWindowId, description, imageUrl, imageAlt);
        return p;
    }

    /// <summary>Updates the basics and bumps the version. A retired package cannot be edited.</summary>
    public void UpdateBasics(string name, string collection, int defaultRooms, int maxRooms, Guid? seasonWindowId,
        string? description, string? imageUrl, string? imageAlt)
    {
        EnsureEditable();
        ApplyBasics(name, collection, defaultRooms, maxRooms, seasonWindowId, description, imageUrl, imageAlt);
    }

    /// <summary>Replaces all scopes and items of a part and bumps the version.</summary>
    public void ReplacePart(PackagePartKind kind, IReadOnlyList<ScopeDraft> scopes)
    {
        EnsureEditable();
        Part(kind).Replace(scopes);
        Version++;
    }

    /// <summary>Appends a new price row (next version, effective date) per draft and bumps the package version.</summary>
    public void SetPrices(IReadOnlyList<PriceDraft> drafts, DateTimeOffset now)
    {
        EnsureEditable();
        var errors = PackagePartPrice.Validate(drafts);
        if (errors.Count > 0) throw new ArgumentException(string.Join(" ", errors.Values));
        foreach (var d in drafts)
        {
            var next = _prices.Where(x => x.Part == d.Part && x.TierId == d.TierId).Select(x => x.Version).DefaultIfEmpty(0).Max() + 1;
            _prices.Add(PackagePartPrice.Next(Id, d, next, now));
        }
        Version++;
    }

    /// <summary>The price row in force for the part and tier at <paramref name="at"/>: latest effective date, then highest version.</summary>
    public PackagePartPrice? PriceAt(PackagePartKind part, Guid tierId, DateTimeOffset at) =>
        _prices.Where(x => x.Part == part && x.TierId == tierId && x.EffectiveFrom <= at)
            .OrderByDescending(x => x.EffectiveFrom).ThenByDescending(x => x.Version).FirstOrDefault();

    private PackagePartPrice? LatestPrice(PackagePartKind part, Guid tierId) =>
        _prices.Where(x => x.Part == part && x.TierId == tierId).OrderByDescending(x => x.EffectiveFrom).ThenByDescending(x => x.Version).FirstOrDefault();

    /// <summary>What still blocks publishing (AC-025); empty when the package is complete.</summary>
    public IReadOnlyList<string> MissingForPublish(IReadOnlyList<Tier> tiers, Season? window)
    {
        var missing = new List<string>();
        foreach (var part in _parts.OrderBy(p => p.Kind))
        {
            var label = part.Kind == PackagePartKind.Interior ? "Interior" : "Exterior";
            if (part.Scopes.Count == 0) missing.Add($"{label}: add at least one {(part.Kind == PackagePartKind.Interior ? "room type" : "area")}");
            foreach (var t in tiers.OrderBy(t => t.SortOrder))
            {
                if (!part.HasItemsForTier(t.Id)) missing.Add($"{label}: items for {t.Name}");
                var price = LatestPrice(part.Kind, t.Id);
                if (price is null) missing.Add($"{label}: price for {t.Name}");
                else if (part.Kind == PackagePartKind.Interior && price.ExtraRoomPrice is null) missing.Add($"Interior: extra-room price for {t.Name}");
            }
        }
        if (DefaultRooms < 1) missing.Add("Default room count");
        if (MaxRooms < DefaultRooms) missing.Add("Maximum rooms (at least the default room count)");
        if (string.IsNullOrWhiteSpace(ImageAlt)) missing.Add("Image alt text");
        if (SeasonWindowId is null) missing.Add("Seasonal window");
        else if (window is null) missing.Add("Seasonal window (the chosen season no longer exists)");
        else if (window.Collection != Collection) missing.Add($"Seasonal window for the {Collection} collection");
        return missing;
    }

    /// <summary>Moves a DRAFT package to PUBLISHED; the caller checks <see cref="MissingForPublish"/> first.</summary>
    public void Publish()
    {
        if (Status != PackageStatus.Draft) throw new InvalidOperationException("Only a draft package can be published.");
        Status = PackageStatus.Published;
        Version++;
    }

    /// <summary>Moves a PUBLISHED package to RETIRED: hidden from new selections and quotes.</summary>
    public void Retire()
    {
        if (Status != PackageStatus.Published) throw new InvalidOperationException("Only a published package can be retired.");
        Status = PackageStatus.Retired;
        Version++;
    }

    /// <summary>True when the package may appear in the catalog and in new quotes.</summary>
    public bool IsOrderable => Status == PackageStatus.Published;

    private void EnsureEditable()
    {
        if (Status == PackageStatus.Retired) throw new InvalidOperationException("A retired package cannot be edited.");
    }

    private void ApplyBasics(string name, string collection, int defaultRooms, int maxRooms, Guid? seasonWindowId,
        string? description, string? imageUrl, string? imageAlt)
    {
        var errors = Validate(name, collection, defaultRooms, maxRooms, description, imageUrl, imageAlt);
        if (errors.Count > 0) throw new ArgumentException(string.Join(" ", errors.Values));
        Name = name.Trim();
        Collection = collection;
        DefaultRooms = defaultRooms;
        MaxRooms = maxRooms;
        SeasonWindowId = seasonWindowId;
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        ImageUrl = string.IsNullOrWhiteSpace(imageUrl) ? null : imageUrl.Trim();
        ImageAlt = string.IsNullOrWhiteSpace(imageAlt) ? null : imageAlt.Trim();
        Version++;
    }
}

/// <summary>Audit entry for a package write: who, what, which version, when (ADR-006). No personal data beyond the staff id.</summary>
public sealed class PackageAuditEntry
{
    private PackageAuditEntry() { }

    public Guid Id { get; private set; }
    public Guid PackageId { get; private set; }
    public int Version { get; private set; }
    /// <summary>CREATED, UPDATED, PART_SAVED, PRICES_SAVED, PUBLISHED or RETIRED.</summary>
    public string Action { get; private set; } = "";
    public Guid ActorStaffId { get; private set; }
    public DateTimeOffset At { get; private set; }

    public static PackageAuditEntry Record(Package p, string action, Guid actor, DateTimeOffset at) => new()
    {
        Id = Guid.NewGuid(), PackageId = p.Id, Version = p.Version, Action = action, ActorStaffId = actor, At = at,
    };
}
