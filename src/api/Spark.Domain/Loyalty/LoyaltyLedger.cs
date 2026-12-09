namespace Spark.Domain.Loyalty;

public enum LoyaltyEntryKind { Earn, Redeem, Reversal, Restore }

/// <summary>A reward a customer can redeem points for: a fixed discount in minor units (AC-051).</summary>
public sealed record LoyaltyReward(string Id, string Name, int Points, long ValueMinor);

/// <summary>
/// One row of the append-only loyalty ledger (contract pricing v2, Loyalty). <see cref="Points"/> is signed: Earn and Restore add,
/// Redeem and Reversal subtract. <see cref="Key"/> is unique, which makes earn, redeem and refund idempotent per order.
/// </summary>
public sealed class LoyaltyEntry
{
    public const int MaxRefLength = 64;
    public const int MaxDescriptionLength = 200;

    private LoyaltyEntry() { }

    public Guid Id { get; private set; }
    public Guid AccountId { get; private set; }
    public LoyaltyEntryKind Kind { get; private set; }
    public int Points { get; private set; }
    public string OrderRef { get; private set; } = "";
    public string? LineRef { get; private set; }
    public string Key { get; private set; } = "";
    public string Description { get; private set; } = "";
    /// <summary>Earn only: the eligible amount, tier and rate the points were computed from.</summary>
    public long? EligibleMinor { get; private set; }
    public string? TierCode { get; private set; }
    public decimal? Rate { get; private set; }
    /// <summary>Redeem only: the discount the points bought.</summary>
    public long? ValueMinor { get; private set; }
    public DateTimeOffset At { get; private set; }

    public static string EarnKey(Guid account, string order, string line) => $"EARN:{account:N}:{order}:{line}";
    public static string RedeemKey(Guid account, string order) => $"REDEEM:{account:N}:{order}";
    public static string ReversalKey(Guid account, string order) => $"REVERSAL:{account:N}:{order}";
    public static string RestoreKey(Guid account, string order) => $"RESTORE:{account:N}:{order}";

    public static LoyaltyEntry Earn(Guid account, string order, string line, string tier, long eligibleMinor, decimal rate, int points, string description, DateTimeOffset at) => new()
    {
        Id = Guid.NewGuid(), AccountId = account, Kind = LoyaltyEntryKind.Earn, Points = points, OrderRef = order, LineRef = line,
        Key = EarnKey(account, order, line), Description = Trim(description), EligibleMinor = eligibleMinor, TierCode = tier, Rate = rate, At = at,
    };

    public static LoyaltyEntry Redeem(Guid account, string order, LoyaltyReward reward, DateTimeOffset at) => new()
    {
        Id = Guid.NewGuid(), AccountId = account, Kind = LoyaltyEntryKind.Redeem, Points = -reward.Points, OrderRef = order,
        Key = RedeemKey(account, order), Description = Trim($"Redeemed: {reward.Name}"), ValueMinor = reward.ValueMinor, At = at,
    };

    public static LoyaltyEntry Reversal(Guid account, string order, int points, DateTimeOffset at) => new()
    {
        Id = Guid.NewGuid(), AccountId = account, Kind = LoyaltyEntryKind.Reversal, Points = -Math.Abs(points), OrderRef = order,
        Key = ReversalKey(account, order), Description = "Reversed: refund on an order", At = at,
    };

    public static LoyaltyEntry Restore(Guid account, string order, int points, DateTimeOffset at) => new()
    {
        Id = Guid.NewGuid(), AccountId = account, Kind = LoyaltyEntryKind.Restore, Points = Math.Abs(points), OrderRef = order,
        Key = RestoreKey(account, order), Description = "Restored: refund on an order", At = at,
    };

    private static string Trim(string s) => s.Length > MaxDescriptionLength ? s[..MaxDescriptionLength] : s;
}

/// <summary>Earn rate (points per whole dollar) of one tier, effective from a date. Changing a rate adds a row, so earlier completions keep their rate (AC-054).</summary>
public sealed class LoyaltyRate
{
    private LoyaltyRate() { }

    public Guid Id { get; private set; }
    public string TierCode { get; private set; } = "";
    public decimal EarnRate { get; private set; }
    public DateTimeOffset EffectiveFrom { get; private set; }

    public static LoyaltyRate Create(string tierCode, decimal earnRate, DateTimeOffset effectiveFrom) =>
        new() { Id = Guid.NewGuid(), TierCode = tierCode, EarnRate = earnRate, EffectiveFrom = effectiveFrom };
}

/// <summary>Pure loyalty rules: default rates, rewards, points arithmetic and rate lookup.</summary>
public static class LoyaltyRules
{
    public const decimal MaxEarnRate = 100m;

    public static readonly string[] TierOrder = ["ESSENTIAL", "SIGNATURE", "PREMIUM"];

    /// <summary>Rates in force until staff configure others (prototype: 1, 1.5 and 2 points per dollar).</summary>
    public static readonly IReadOnlyDictionary<string, decimal> DefaultRates =
        new Dictionary<string, decimal> { ["ESSENTIAL"] = 1m, ["SIGNATURE"] = 1.5m, ["PREMIUM"] = 2m };

    public static readonly IReadOnlyList<LoyaltyReward> Rewards =
    [
        new("REWARD_25", "$25 off your next order", 500, 2500),
        new("REWARD_60", "$60 off your next order", 1200, 6000),
    ];

    public static string? NormalizeTier(string? code)
    {
        var c = (code ?? "").Trim().ToUpperInvariant();
        return TierOrder.Contains(c) ? c : null;
    }

    public static LoyaltyReward? FindReward(string? id) =>
        Rewards.FirstOrDefault(r => string.Equals(r.Id, id?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Whole points: eligible amount (minor units) x rate per dollar, rounded down.</summary>
    public static int Points(long eligibleMinor, decimal ratePerDollar) =>
        (int)Math.Min(int.MaxValue, Math.Floor(Math.Max(0, eligibleMinor) * ratePerDollar / 100m));

    /// <summary>The rate in force for a tier at a moment: the latest row effective on or before it, else the default.</summary>
    public static decimal RateAt(IEnumerable<LoyaltyRate> rates, string tierCode, DateTimeOffset at) =>
        rates.Where(r => r.TierCode == tierCode && r.EffectiveFrom <= at).OrderByDescending(r => r.EffectiveFrom).Select(r => (decimal?)r.EarnRate).FirstOrDefault()
        ?? DefaultRates[tierCode];

    /// <summary>True when the rates in force at a moment never decrease from Essential to Signature to Premium.</summary>
    public static bool IsOrdered(IReadOnlyList<LoyaltyRate> rates, DateTimeOffset at)
    {
        var e = RateAt(rates, TierOrder[0], at);
        var s = RateAt(rates, TierOrder[1], at);
        var p = RateAt(rates, TierOrder[2], at);
        return e <= s && s <= p;
    }

    public static bool IsValidRate(decimal? rate) => rate is >= 0 and <= MaxEarnRate && decimal.Round(rate.Value, 4) == rate.Value;
}
