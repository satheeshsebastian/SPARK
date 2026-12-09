namespace Spark.Domain.Catalog;

/// <summary>
/// A service tier (AC-017). The set is fixed to Essential, Signature and Premium (identified by <see cref="Code"/>);
/// name, description and quality rules are editable. Every change bumps <see cref="Version"/> (Q21 / ADR-006).
/// </summary>
public sealed class Tier
{
    public const int MaxNameLength = 60;
    public const int MaxDescriptionLength = 500;
    public const int MaxQualityRulesLength = 1000;

    /// <summary>The three fixed tiers: code, default name, sort order.</summary>
    public static readonly IReadOnlyList<(string Code, string DefaultName, int SortOrder)> FixedTiers =
        [("ESSENTIAL", "Essential", 1), ("SIGNATURE", "Signature", 2), ("PREMIUM", "Premium", 3)];

    private Tier() { }

    public Guid Id { get; private set; }
    public string Code { get; private set; } = "";
    public string Name { get; private set; } = "";
    public string? Description { get; private set; }
    public string? QualityRules { get; private set; }
    public int SortOrder { get; private set; }
    public int Version { get; private set; }

    /// <summary>Validates the editable fields; messages are keyed by field name and empty when valid.</summary>
    public static IReadOnlyDictionary<string, string> Validate(string? name, string? description, string? qualityRules)
    {
        var e = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(name)) e["name"] = "Name is required.";
        else if (name.Trim().Length > MaxNameLength) e["name"] = $"Name must be at most {MaxNameLength} characters.";
        if (description is { Length: > MaxDescriptionLength }) e["description"] = $"Description must be at most {MaxDescriptionLength} characters.";
        if (qualityRules is { Length: > MaxQualityRulesLength }) e["qualityRules"] = $"Quality rules must be at most {MaxQualityRulesLength} characters.";
        return e;
    }

    /// <summary>Normalizes a tier code (trim, upper case); null when it is not one of the three fixed tiers.</summary>
    public static string? NormalizeCode(string? code)
    {
        var c = (code ?? "").Trim().ToUpperInvariant();
        return FixedTiers.Any(t => t.Code == c) ? c : null;
    }

    public static Tier Create(string code, string name, string? description, string? qualityRules)
    {
        var normalized = NormalizeCode(code) ?? throw new ArgumentException("Tier must be Essential, Signature or Premium.", nameof(code));
        var tier = new Tier { Id = Guid.NewGuid(), Code = normalized, SortOrder = FixedTiers.First(t => t.Code == normalized).SortOrder };
        tier.Apply(name, description, qualityRules);
        return tier;
    }

    public void Update(string name, string? description, string? qualityRules) => Apply(name, description, qualityRules);

    private void Apply(string name, string? description, string? qualityRules)
    {
        var errors = Validate(name, description, qualityRules);
        if (errors.Count > 0) throw new ArgumentException(string.Join(" ", errors.Values));
        Name = name.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        QualityRules = string.IsNullOrWhiteSpace(qualityRules) ? null : qualityRules.Trim();
        Version++;
    }
}

/// <summary>Audit entry for a tier, room type, exterior area or add-on write: who, what, which version, when (ADR-006). No personal data beyond the staff id.</summary>
public sealed class CatalogConfigAuditEntry
{
    private CatalogConfigAuditEntry() { }

    public Guid Id { get; private set; }
    /// <summary>TIER, ROOM_TYPE, EXTERIOR_AREA or ADDON.</summary>
    public string EntityType { get; private set; } = "";
    public Guid EntityId { get; private set; }
    public int Version { get; private set; }
    public string Action { get; private set; } = "";
    public Guid ActorStaffId { get; private set; }
    public string Label { get; private set; } = "";
    public DateTimeOffset At { get; private set; }

    public static CatalogConfigAuditEntry Record(string entityType, Guid entityId, int version, string action, Guid actor, string label, DateTimeOffset at) => new()
    {
        Id = Guid.NewGuid(), EntityType = entityType, EntityId = entityId, Version = version, Action = action, ActorStaffId = actor,
        Label = label.Length > 100 ? label[..100] : label, At = at,
    };
}
