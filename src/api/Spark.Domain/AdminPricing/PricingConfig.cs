using System.Text.Json;
using System.Text.RegularExpressions;
using Spark.Domain.Catalog;
using Spark.Domain.Loyalty;

namespace Spark.Domain.AdminPricing;

/// <summary>
/// One immutable, effective-dated version of the admin pricing configuration (AC-087): add-on and fee prices, gift terms, the discount cap,
/// discount rule eligibility and the loyalty points rate per tier. A save never edits a version, it appends the next one, so a confirmed
/// order that recorded the version it was priced under keeps its price and terms whatever is published later (AC-088).
/// </summary>
public sealed partial class PricingConfig
{
    public const int MaxGiftTermsLength = 2000;
    public const int MaxFees = 20;
    public const int MaxAddOnPrices = 500;
    public const long MaxFeeMinor = 10_000_000;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.General);

    private PricingConfig() { }

    public Guid Id { get; private set; }
    /// <summary>1, 2, 3 ... in the order the versions were saved.</summary>
    public int Version { get; private set; }
    /// <summary>The first day the version applies; it applies until a later effective version takes over.</summary>
    public DateOnly EffectiveFrom { get; private set; }
    public DateTimeOffset CreatedUtc { get; private set; }
    public Guid CreatedByStaffId { get; private set; }
    public string GiftTerms { get; private set; } = "";
    public decimal DiscountCapPct { get; private set; }
    public string AddOnPricesJson { get; private set; } = "{}";
    public string FeesJson { get; private set; } = "{}";
    public string EligibilityJson { get; private set; } = "{}";
    public string LoyaltyRatesJson { get; private set; } = "{}";

    /// <summary>Add-on id to price in minor units (cents).</summary>
    public IReadOnlyDictionary<Guid, long> AddOnPrices => Read<Guid, long>(AddOnPricesJson);
    /// <summary>Fee code (for example SERVICE_FEE) to amount in minor units.</summary>
    public IReadOnlyDictionary<string, long> Fees => Read<string, long>(FeesJson);
    /// <summary>Discount rule id to whether the rule is eligible (active) under this version.</summary>
    public IReadOnlyDictionary<Guid, bool> Eligibility => Read<Guid, bool>(EligibilityJson);
    /// <summary>Tier code (ESSENTIAL, SIGNATURE, PREMIUM) to points per dollar.</summary>
    public IReadOnlyDictionary<string, decimal> LoyaltyRates => Read<string, decimal>(LoyaltyRatesJson);

    [GeneratedRegex("^[A-Z][A-Z0-9_]{0,39}$")]
    private static partial Regex FeeCodePattern();

    public static bool IsValidFeeCode(string? code) => code is not null && FeeCodePattern().IsMatch(code);

    /// <summary>Creates the next version. Callers validate first with <see cref="Validate"/>.</summary>
    public static PricingConfig Create(int version, DateOnly effectiveFrom, DateTimeOffset at, Guid staffId, string giftTerms, decimal capPct,
        IReadOnlyDictionary<Guid, long> addOnPrices, IReadOnlyDictionary<string, long> fees, IReadOnlyDictionary<Guid, bool> eligibility,
        IReadOnlyDictionary<string, decimal> loyaltyRates)
    {
        ArgumentNullException.ThrowIfNull(addOnPrices);
        ArgumentNullException.ThrowIfNull(fees);
        ArgumentNullException.ThrowIfNull(eligibility);
        ArgumentNullException.ThrowIfNull(loyaltyRates);
        return new PricingConfig
        {
            Id = Guid.NewGuid(),
            Version = version,
            EffectiveFrom = effectiveFrom,
            CreatedUtc = at,
            CreatedByStaffId = staffId,
            GiftTerms = giftTerms.Trim(),
            DiscountCapPct = capPct,
            AddOnPricesJson = JsonSerializer.Serialize(addOnPrices.OrderBy(k => k.Key).ToDictionary(k => k.Key, k => k.Value), Json),
            FeesJson = JsonSerializer.Serialize(fees.OrderBy(k => k.Key, StringComparer.Ordinal).ToDictionary(k => k.Key, k => k.Value), Json),
            EligibilityJson = JsonSerializer.Serialize(eligibility.OrderBy(k => k.Key).ToDictionary(k => k.Key, k => k.Value), Json),
            LoyaltyRatesJson = JsonSerializer.Serialize(loyaltyRates.OrderBy(k => k.Key, StringComparer.Ordinal).ToDictionary(k => k.Key, k => k.Value), Json),
        };
    }

    /// <summary>The version in force on a day: the latest saved version whose effective date is on or before it; null when none is yet.</summary>
    public static PricingConfig? ActiveAt(IEnumerable<PricingConfig> versions, DateOnly day) =>
        versions.Where(v => v.EffectiveFrom <= day).OrderByDescending(v => v.EffectiveFrom).ThenByDescending(v => v.Version).FirstOrDefault();

    /// <summary>Field level validation shared by the service; keys are the camelCase field names shown in the forms.</summary>
    public static Dictionary<string, string> Validate(DateOnly? effectiveFrom, DateOnly today, string? giftTerms, decimal? capPct,
        IReadOnlyDictionary<Guid, long>? addOnPrices, IReadOnlyDictionary<string, long>? fees, IReadOnlyDictionary<string, decimal>? loyaltyRates)
    {
        var e = new Dictionary<string, string>();
        if (effectiveFrom is null) e["effectiveFrom"] = "Enter the effective date.";
        else if (effectiveFrom < today) e["effectiveFrom"] = "The effective date cannot be in the past.";
        if (giftTerms is { Length: > MaxGiftTermsLength }) e["giftTerms"] = $"Use at most {MaxGiftTermsLength} characters.";
        if (capPct is not null && (capPct is < 0m or > 100m || decimal.Round(capPct.Value, 2) != capPct))
            e["discountCapPct"] = "Cap must be between 0 and 100.";
        if (addOnPrices is not null)
        {
            if (addOnPrices.Count > MaxAddOnPrices) e["addOnPrices"] = "Too many add-on prices.";
            else if (addOnPrices.Any(p => p.Key == Guid.Empty || p.Value is < 1 or > AddOn.MaxPriceMinor))
                e["addOnPrices"] = "Enter each add-on price above zero and within the limit.";
        }
        if (fees is not null)
        {
            if (fees.Count > MaxFees) e["fees"] = "Too many fees.";
            else if (fees.Any(f => !IsValidFeeCode(f.Key) || f.Value is < 0 or > MaxFeeMinor))
                e["fees"] = "Use a code like SERVICE_FEE and an amount from zero up to the limit.";
        }
        if (loyaltyRates is not null)
        {
            if (loyaltyRates.Any(r => !LoyaltyRules.TierOrder.Contains(r.Key) || !LoyaltyRules.IsValidRate(r.Value)))
                e["loyaltyRates"] = $"Enter points per dollar from 0 to {LoyaltyRules.MaxEarnRate:0} with at most four decimals for Essential, Signature or Premium.";
        }
        return e;
    }

    /// <summary>True when the rates never decrease from Essential to Signature to Premium (contract: TIER_RATE_ORDER).</summary>
    public static bool IsRateOrdered(IReadOnlyDictionary<string, decimal> rates)
    {
        var e = rates.GetValueOrDefault("ESSENTIAL");
        var s = rates.GetValueOrDefault("SIGNATURE");
        var p = rates.GetValueOrDefault("PREMIUM");
        return e <= s && s <= p;
    }

    private static Dictionary<TKey, TValue> Read<TKey, TValue>(string json) where TKey : notnull =>
        JsonSerializer.Deserialize<Dictionary<TKey, TValue>>(string.IsNullOrWhiteSpace(json) ? "{}" : json, Json) ?? [];
}
