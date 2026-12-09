namespace Spark.Domain.Pricing;

/// <summary>Kinds of discount rule (contract pricing v2). Every eligible rule stacks; there are no exclusivity groups (Q12).</summary>
public enum DiscountType { FirstTime, MultiSeason, MultiYear, MultiHome, Promo }

/// <summary>
/// A configurable discount rule (AC-046, AC-047): a percentage of the cart subtotal that applies when the cart is eligible
/// and today lies inside <c>[ValidFrom, ValidTo]</c>. <c>MinCount</c> is the eligibility threshold of the multi-* types
/// (distinct seasons, years or homes in the cart); first-time and promo rules do not use it.
/// </summary>
public sealed class DiscountRule
{
    public const int MaxNameLength = 120;
    public const int DefaultMinCount = 2;

    private DiscountRule() { }

    public Guid Id { get; private set; }
    public string Name { get; private set; } = "";
    public DiscountType Type { get; private set; }
    /// <summary>Percent of the subtotal, greater than 0 and at most 100, two decimals.</summary>
    public decimal Value { get; private set; }
    public int MinCount { get; private set; }
    public DateOnly ValidFrom { get; private set; }
    public DateOnly ValidTo { get; private set; }
    /// <summary>Rules are applied in ascending priority (lower first); the cap cuts the later ones.</summary>
    public int Priority { get; private set; }
    public bool Active { get; private set; } = true;
    public int Version { get; private set; } = 1;

    public static bool TryParseType(string? value, out DiscountType type)
    {
        type = default;
        var normalized = value?.Trim().Replace("_", "", StringComparison.Ordinal);
        return !string.IsNullOrEmpty(normalized) && Enum.TryParse(normalized, true, out type) && Enum.IsDefined(type);
    }

    public static string TypeCode(DiscountType type) => type switch
    {
        DiscountType.FirstTime => "FIRST_TIME",
        DiscountType.MultiSeason => "MULTI_SEASON",
        DiscountType.MultiYear => "MULTI_YEAR",
        DiscountType.MultiHome => "MULTI_HOME",
        _ => "PROMO",
    };

    public static IReadOnlyDictionary<string, string> Validate(string? name, string? type, decimal? value, int? minCount, DateOnly? validFrom, DateOnly? validTo, int? priority)
    {
        var e = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(name)) e["name"] = "Enter a name.";
        else if (name.Trim().Length > MaxNameLength) e["name"] = $"Use at most {MaxNameLength} characters.";
        if (!TryParseType(type, out _)) e["type"] = "Choose FIRST_TIME, MULTI_SEASON, MULTI_YEAR, MULTI_HOME or PROMO.";
        if (value is not > 0m or > 100m) e["value"] = "Enter a percentage above 0 and at most 100.";
        else if (decimal.Round(value.Value, 2) != value.Value) e["value"] = "Use at most two decimals.";
        if (minCount is < 1 or > 20) e["eligibility"] = "The minimum count must be between 1 and 20.";
        if (validFrom is null) e["validFrom"] = "Enter the first valid date.";
        if (validTo is null) e["validTo"] = "Enter the last valid date.";
        else if (validFrom is { } from && validTo < from) e["validTo"] = "The last valid date cannot be before the first.";
        if (priority is null or < 0 or > 10000) e["priority"] = "Priority must be between 0 and 10000.";
        return e;
    }

    public static DiscountRule Create(string name, DiscountType type, decimal value, int? minCount, DateOnly validFrom, DateOnly validTo, int priority) =>
        new DiscountRule { Id = Guid.NewGuid() }.Set(name, type, value, minCount, validFrom, validTo, priority, first: true);

    public void Update(string name, DiscountType type, decimal value, int? minCount, DateOnly validFrom, DateOnly validTo, int priority, bool active)
    {
        Set(name, type, value, minCount, validFrom, validTo, priority, first: false);
        Active = active;
    }

    private DiscountRule Set(string name, DiscountType type, decimal value, int? minCount, DateOnly validFrom, DateOnly validTo, int priority, bool first)
    {
        Name = name.Trim();
        Type = type;
        Value = value;
        MinCount = type is DiscountType.MultiSeason or DiscountType.MultiYear or DiscountType.MultiHome ? minCount ?? DefaultMinCount : 0;
        ValidFrom = validFrom;
        ValidTo = validTo;
        Priority = priority;
        if (!first) Version++;
        return this;
    }

    public bool IsWithinValidity(DateOnly today) => Active && today >= ValidFrom && today <= ValidTo;
}

/// <summary>The single global cap on the total discount, as a percentage of the subtotal (placeholder 30, AC-049).</summary>
public sealed class DiscountCap
{
    public const decimal DefaultMaxPct = 30m;
    public const int SingletonId = 1;

    private DiscountCap() { }

    public int Id { get; private set; } = SingletonId;
    public decimal MaxDiscountPct { get; private set; } = DefaultMaxPct;
    public int Version { get; private set; } = 1;

    public static bool IsValid(decimal? pct) => pct is >= 0m and <= 100m && decimal.Round(pct.Value, 2) == pct.Value;

    public static DiscountCap Default() => new();

    public void Set(decimal pct)
    {
        if (!IsValid(pct)) throw new ArgumentOutOfRangeException(nameof(pct));
        MaxDiscountPct = pct;
        Version++;
    }
}
