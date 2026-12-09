using Spark.Domain.Loyalty;

namespace Spark.Application.Loyalty;

public enum LoyaltyOutcome { Ok, Invalid, NotFound, InsufficientPoints, Conflict, RateOrder }

public sealed record EarnRequest(string? OrderRef, string? LineRef, string? TierCode, long? EligibleMinor, DateTimeOffset? CompletedAt, string? Description = null);

public sealed record LoyaltyEntryResult(LoyaltyOutcome Outcome, LoyaltyEntry? Entry = null, bool Duplicate = false, long? PayableAfterMinor = null,
    int Balance = 0, IReadOnlyDictionary<string, string>? Errors = null);

public sealed record RefundResult(LoyaltyOutcome Outcome, int ReversedPoints = 0, int RestoredPoints = 0, int Balance = 0, bool Duplicate = false);

public sealed record LoyaltySummary(int Balance, IReadOnlyList<LoyaltyEntry> Activity, IReadOnlyList<TierRateView> Rates);

public sealed record TierRateView(string TierCode, decimal EarnRate);

/// <summary>Points earned and redeemed on one order, for display on the order (AC-050, AC-051).</summary>
public sealed record OrderLoyalty(string OrderRef, int Earned, int Redeemed, long RedeemedValueMinor, int Reversed, int Restored);

public sealed record RateResult(LoyaltyOutcome Outcome, IReadOnlyList<LoyaltyRate>? Rates = null, IReadOnlyDictionary<string, string>? Errors = null);

public interface ILoyaltyLedgerRepository
{
    Task<IReadOnlyList<LoyaltyEntry>> ListAsync(Guid accountId, CancellationToken ct = default);
    Task<LoyaltyEntry?> FindByKeyAsync(string key, CancellationToken ct = default);
    Task AddAsync(LoyaltyEntry entry, CancellationToken ct = default);
    Task<IReadOnlyList<LoyaltyRate>> ListRatesAsync(CancellationToken ct = default);
    Task AddRateAsync(LoyaltyRate rate, CancellationToken ct = default);
}

public interface ILoyaltyLedgerService
{
    /// <summary>Credits points for a completed line at the tier rate in force at completion. Idempotent per order line (AC-050, AC-054).</summary>
    Task<LoyaltyEntryResult> EarnAsync(Guid accountId, EarnRequest? request, CancellationToken ct = default);
    /// <summary>Redeems a reward against an order. Idempotent per order; <c>PayableAfterMinor</c> is the reduced payable when a payable was given (AC-051).</summary>
    Task<LoyaltyEntryResult> RedeemAsync(Guid accountId, string? orderRef, string? rewardId, long? payableMinor, CancellationToken ct = default);
    /// <summary>Reverses earned points and restores redeemed points of an order (AC-052). Idempotent per order.</summary>
    Task<RefundResult> RefundAsync(Guid accountId, string? orderRef, CancellationToken ct = default);
    Task<LoyaltySummary> GetSummaryAsync(Guid accountId, CancellationToken ct = default);
    Task<OrderLoyalty?> GetOrderAsync(Guid accountId, string? orderRef, CancellationToken ct = default);
    IReadOnlyList<LoyaltyReward> Rewards();
    Task<IReadOnlyList<TierRateView>> GetRatesAsync(DateTimeOffset? at = null, CancellationToken ct = default);
    Task<RateResult> SetRateAsync(string? tierCode, decimal? earnRate, DateTimeOffset? effectiveFrom, CancellationToken ct = default);
}

/// <summary>
/// Tier-based loyalty ledger (UC-009). It is its own API for checkout to compose later: it never touches the frozen quote calculator or
/// pricing summary. Customer authentication and staff authorization are done in the API layer.
/// </summary>
public sealed class LoyaltyLedgerService(ILoyaltyLedgerRepository repo, TimeProvider? time = null) : ILoyaltyLedgerService, IApplicationService
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    public async Task<LoyaltyEntryResult> EarnAsync(Guid accountId, EarnRequest? request, CancellationToken ct = default)
    {
        var errors = new Dictionary<string, string>();
        var order = Ref(request?.OrderRef, "orderRef", errors);
        var line = Ref(request?.LineRef, "lineRef", errors);
        var tier = LoyaltyRules.NormalizeTier(request?.TierCode);
        if (tier is null) errors["tierCode"] = "Choose Essential, Signature or Premium.";
        if (request?.EligibleMinor is null or < 0) errors["eligibleMinor"] = "Enter the eligible amount in minor units (zero or more).";
        if (accountId == Guid.Empty) errors["accountId"] = "Choose a customer.";
        if (errors.Count > 0) return new LoyaltyEntryResult(LoyaltyOutcome.Invalid, Errors: errors);

        if (await repo.FindByKeyAsync(LoyaltyEntry.EarnKey(accountId, order!, line!), ct) is { } existing)
            return new LoyaltyEntryResult(LoyaltyOutcome.Ok, existing, true, Balance: await BalanceAsync(accountId, ct));

        var at = request!.CompletedAt ?? _time.GetUtcNow();
        var rate = LoyaltyRules.RateAt(await repo.ListRatesAsync(ct), tier!, at);
        var points = LoyaltyRules.Points(request.EligibleMinor!.Value, rate);
        var label = string.IsNullOrWhiteSpace(request.Description) ? $"Earned: service complete ({Title(tier!)})" : request.Description.Trim();
        var entry = LoyaltyEntry.Earn(accountId, order!, line!, tier!, request.EligibleMinor.Value, rate, points, label, at);
        await repo.AddAsync(entry, ct);
        return new LoyaltyEntryResult(LoyaltyOutcome.Ok, entry, Balance: await BalanceAsync(accountId, ct));
    }

    public async Task<LoyaltyEntryResult> RedeemAsync(Guid accountId, string? orderRef, string? rewardId, long? payableMinor, CancellationToken ct = default)
    {
        var errors = new Dictionary<string, string>();
        var order = Ref(orderRef, "orderRef", errors);
        var reward = LoyaltyRules.FindReward(rewardId);
        if (reward is null) errors["rewardId"] = "Choose a reward.";
        if (payableMinor is < 0) errors["payableMinor"] = "The payable amount cannot be negative.";
        if (errors.Count > 0) return new LoyaltyEntryResult(LoyaltyOutcome.Invalid, Errors: errors);

        var history = await repo.ListAsync(accountId, ct);
        var balance = history.Sum(e => e.Points);
        if (history.FirstOrDefault(e => e.Key == LoyaltyEntry.RedeemKey(accountId, order!)) is { } prior)
        {
            // Same order: the same reward is a replay; a different reward is a conflict.
            return prior.Points == -reward!.Points
                ? new LoyaltyEntryResult(LoyaltyOutcome.Ok, prior, true, PayableAfter(payableMinor, prior.ValueMinor ?? 0), balance)
                : new LoyaltyEntryResult(LoyaltyOutcome.Conflict, prior, Balance: balance);
        }
        if (history.Any(e => e.Key == LoyaltyEntry.ReversalKey(accountId, order!) || e.Key == LoyaltyEntry.RestoreKey(accountId, order!)))
            return new LoyaltyEntryResult(LoyaltyOutcome.Conflict, Balance: balance);
        if (balance < reward!.Points) return new LoyaltyEntryResult(LoyaltyOutcome.InsufficientPoints, Balance: balance);

        var entry = LoyaltyEntry.Redeem(accountId, order!, reward, _time.GetUtcNow());
        await repo.AddAsync(entry, ct);
        return new LoyaltyEntryResult(LoyaltyOutcome.Ok, entry, PayableAfterMinor: PayableAfter(payableMinor, reward.ValueMinor), Balance: balance - reward.Points);
    }

    public async Task<RefundResult> RefundAsync(Guid accountId, string? orderRef, CancellationToken ct = default)
    {
        var errors = new Dictionary<string, string>();
        var order = Ref(orderRef, "orderRef", errors);
        if (errors.Count > 0) return new RefundResult(LoyaltyOutcome.Invalid);

        var history = await repo.ListAsync(accountId, ct);
        var forOrder = history.Where(e => e.OrderRef == order).ToList();
        var earned = forOrder.Where(e => e.Kind == LoyaltyEntryKind.Earn).Sum(e => e.Points);
        var redeemed = -forOrder.Where(e => e.Kind == LoyaltyEntryKind.Redeem).Sum(e => e.Points);
        if (earned == 0 && redeemed == 0 && forOrder.Count == 0) return new RefundResult(LoyaltyOutcome.NotFound);
        var already = forOrder.Where(e => e.Kind is LoyaltyEntryKind.Reversal or LoyaltyEntryKind.Restore).ToList();
        var balance = history.Sum(e => e.Points);
        if (already.Count > 0)
            return new RefundResult(LoyaltyOutcome.Ok, -already.Where(e => e.Kind == LoyaltyEntryKind.Reversal).Sum(e => e.Points),
                already.Where(e => e.Kind == LoyaltyEntryKind.Restore).Sum(e => e.Points), balance, true);

        var now = _time.GetUtcNow();
        var restored = 0;
        if (redeemed > 0)
        {
            await repo.AddAsync(LoyaltyEntry.Restore(accountId, order!, redeemed, now), ct);
            restored = redeemed;
            balance += redeemed;
        }
        // The balance never goes below zero: points already spent are not clawed back beyond what remains.
        var reversed = Math.Min(earned, Math.Max(0, balance));
        if (earned > 0)
        {
            await repo.AddAsync(LoyaltyEntry.Reversal(accountId, order!, reversed, now), ct);
            balance -= reversed;
        }
        return new RefundResult(LoyaltyOutcome.Ok, reversed, restored, balance);
    }

    public async Task<LoyaltySummary> GetSummaryAsync(Guid accountId, CancellationToken ct = default)
    {
        var history = await repo.ListAsync(accountId, ct);
        return new LoyaltySummary(history.Sum(e => e.Points), history.OrderByDescending(e => e.At).ThenBy(e => e.Key, StringComparer.Ordinal).ToList(),
            await GetRatesAsync(null, ct));
    }

    public async Task<OrderLoyalty?> GetOrderAsync(Guid accountId, string? orderRef, CancellationToken ct = default)
    {
        var order = orderRef?.Trim();
        if (string.IsNullOrEmpty(order) || order.Length > LoyaltyEntry.MaxRefLength) return null;
        var rows = (await repo.ListAsync(accountId, ct)).Where(e => e.OrderRef == order).ToList();
        if (rows.Count == 0) return null;
        int Sum(LoyaltyEntryKind k) => rows.Where(e => e.Kind == k).Sum(e => Math.Abs(e.Points));
        return new OrderLoyalty(order, Sum(LoyaltyEntryKind.Earn), Sum(LoyaltyEntryKind.Redeem),
            rows.Where(e => e.Kind == LoyaltyEntryKind.Redeem).Sum(e => e.ValueMinor ?? 0), Sum(LoyaltyEntryKind.Reversal), Sum(LoyaltyEntryKind.Restore));
    }

    public IReadOnlyList<LoyaltyReward> Rewards() => LoyaltyRules.Rewards;

    public async Task<IReadOnlyList<TierRateView>> GetRatesAsync(DateTimeOffset? at = null, CancellationToken ct = default)
    {
        var rates = await repo.ListRatesAsync(ct);
        var when = at ?? _time.GetUtcNow();
        return LoyaltyRules.TierOrder.Select(t => new TierRateView(t, LoyaltyRules.RateAt(rates, t, when))).ToList();
    }

    public async Task<RateResult> SetRateAsync(string? tierCode, decimal? earnRate, DateTimeOffset? effectiveFrom, CancellationToken ct = default)
    {
        var errors = new Dictionary<string, string>();
        var tier = LoyaltyRules.NormalizeTier(tierCode);
        if (tier is null) errors["tierCode"] = "Choose Essential, Signature or Premium.";
        if (!LoyaltyRules.IsValidRate(earnRate)) errors["earnRate"] = $"Enter points per dollar from 0 to {LoyaltyRules.MaxEarnRate:0} with at most four decimals.";
        if (errors.Count > 0) return new RateResult(LoyaltyOutcome.Invalid, Errors: errors);

        // Past completions keep their rate, so a rate takes effect from now at the earliest.
        var now = _time.GetUtcNow();
        var from = effectiveFrom is { } f && f > now ? f : now;
        var rates = (await repo.ListRatesAsync(ct)).Append(LoyaltyRate.Create(tier!, earnRate!.Value, from)).ToList();
        var moments = rates.Select(r => r.EffectiveFrom).Where(d => d >= from).Append(from).Distinct();
        if (moments.Any(m => !LoyaltyRules.IsOrdered(rates, m)))
            return new RateResult(LoyaltyOutcome.RateOrder, Errors: new Dictionary<string, string> { ["earnRate"] = "A higher tier must earn at least as many points as a lower tier." });

        await repo.AddRateAsync(rates[^1], ct);
        return new RateResult(LoyaltyOutcome.Ok, rates);
    }

    private async Task<int> BalanceAsync(Guid accountId, CancellationToken ct) => (await repo.ListAsync(accountId, ct)).Sum(e => e.Points);

    private static long? PayableAfter(long? payable, long value) => payable is null ? null : Math.Max(0, payable.Value - value);

    private static string? Ref(string? value, string field, Dictionary<string, string> errors)
    {
        var v = value?.Trim();
        if (string.IsNullOrEmpty(v) || v.Length > LoyaltyEntry.MaxRefLength || v.Any(char.IsControl))
        {
            errors[field] = $"Enter a reference of 1 to {LoyaltyEntry.MaxRefLength} characters.";
            return null;
        }
        return v;
    }

    private static string Title(string code) => code[0] + code[1..].ToLowerInvariant();
}
