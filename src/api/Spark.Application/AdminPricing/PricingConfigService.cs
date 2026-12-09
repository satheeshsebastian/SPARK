using System.Globalization;
using Spark.Application.Authorization;
using Spark.Application.Loyalty;
using Spark.Application.Pricing;
using Spark.Domain.AdminPricing;
using Spark.Domain.Audit;
using Spark.Domain.Loyalty;

namespace Spark.Application.AdminPricing;

public enum PricingConfigOutcome { Ok, Invalid, RateOrder, NotFound }

/// <summary>
/// What a Central Admin sends. A null section keeps the value of the latest version, so each admin screen (prices and gift terms,
/// discounts and cap, loyalty rules) saves only its own section and still produces one complete new version (AC-087).
/// </summary>
public sealed record PricingConfigInput(
    DateOnly? EffectiveFrom,
    string? GiftTerms,
    IReadOnlyDictionary<Guid, long>? AddOnPrices,
    IReadOnlyDictionary<string, long>? Fees,
    decimal? DiscountCapPct,
    IReadOnlyDictionary<Guid, bool>? DiscountEligibility,
    IReadOnlyDictionary<string, decimal>? LoyaltyRates);

/// <summary>A complete configuration as the admin sees it; Version 0 is the baseline taken from the live rules before any version is saved.</summary>
public sealed record PricingConfigSnapshot(
    int Version,
    DateOnly? EffectiveFrom,
    string GiftTerms,
    decimal DiscountCapPct,
    IReadOnlyDictionary<Guid, long> AddOnPrices,
    IReadOnlyDictionary<string, long> Fees,
    IReadOnlyDictionary<Guid, bool> DiscountEligibility,
    IReadOnlyDictionary<string, decimal> LoyaltyRates,
    DateTimeOffset? CreatedUtc);

public sealed record PricingVersionSummary(int Version, DateOnly EffectiveFrom, DateTimeOffset CreatedUtc, Guid CreatedByStaffId);

/// <summary>The version in force on the requested day plus every saved version (the newest last).</summary>
public sealed record PricingConfigView(PricingConfigSnapshot Active, IReadOnlyList<PricingVersionSummary> Versions);

public sealed record PricingConfigResult(
    PricingConfigOutcome Outcome,
    PricingConfigSnapshot? Config = null,
    Guid? AuditEntryId = null,
    IReadOnlyDictionary<string, string>? Errors = null);

/// <summary>Filters of the audit log; all optional. Dates are UTC days, inclusive.</summary>
public sealed record AuditFilter(string? Actor = null, string? Area = null, DateOnly? From = null, DateOnly? To = null, int Limit = 200);

public interface IPricingConfigRepository
{
    Task<IReadOnlyList<PricingConfig>> ListAsync(CancellationToken ct = default);
    Task AddAsync(PricingConfig config, CancellationToken ct = default);
}

/// <summary>Append-only audit storage: there is deliberately no update and no delete.</summary>
public interface IAuditRepository
{
    Task AddAsync(AuditEntry entry, CancellationToken ct = default);
    Task<IReadOnlyList<AuditEntry>> ListAsync(CancellationToken ct = default);
}

/// <summary>Records audit entries (AC-089). Other administrative services call this when a price, package, promotion or refund changes.</summary>
public interface IAuditLog
{
    /// <summary>Appends an entry for the actor (resolved to a name) at the current time and returns its id.</summary>
    Task<Guid> RecordAsync(Guid actorId, string area, string action, string? before, string? after, CancellationToken ct = default);

    /// <summary>Entries newest first, optionally filtered by actor name, area and UTC day range.</summary>
    Task<IReadOnlyList<AuditEntry>> ListAsync(AuditFilter? filter, CancellationToken ct = default);
}

public interface IPricingConfigService
{
    /// <summary>The version in force on <paramref name="asOf"/> (today by default) and the version list. Due cap and eligibility settings are applied first.</summary>
    Task<PricingConfigView> GetAsync(DateOnly? asOf = null, CancellationToken ct = default);

    /// <summary>The saved version with this number, or null. Orders that recorded a version read their price and terms from it (AC-088).</summary>
    Task<PricingConfigSnapshot?> GetVersionAsync(int version, CancellationToken ct = default);

    /// <summary>Saves the next version, effective on its date, and writes an audit entry with before and after values (AC-087, AC-089).</summary>
    Task<PricingConfigResult> SaveAsync(Guid actorStaffId, PricingConfigInput? input, CancellationToken ct = default);
}

/// <summary>Audit log: appends entries and lists them. Registered by the IApplicationService scan.</summary>
public sealed class AuditLog : IAuditLog, IApplicationService
{
    private readonly IAuditRepository _repo;
    private readonly IStaffRepository _staff;
    private readonly TimeProvider _time;

    public AuditLog(IAuditRepository repo, IStaffRepository staff, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(repo);
        ArgumentNullException.ThrowIfNull(staff);
        _repo = repo;
        _staff = staff;
        _time = time ?? TimeProvider.System;
    }

    public async Task<Guid> RecordAsync(Guid actorId, string area, string action, string? before, string? after, CancellationToken ct = default)
    {
        var name = (await _staff.FindByIdAsync(actorId, ct))?.Name;
        var entry = AuditEntry.Create(_time.GetUtcNow(), actorId, name, area, action, before, after);
        await _repo.AddAsync(entry, ct);
        return entry.Id;
    }

    public async Task<IReadOnlyList<AuditEntry>> ListAsync(AuditFilter? filter, CancellationToken ct = default)
    {
        var f = filter ?? new AuditFilter();
        IEnumerable<AuditEntry> q = await _repo.ListAsync(ct);
        if (!string.IsNullOrWhiteSpace(f.Actor)) q = q.Where(e => e.ActorName.Contains(f.Actor.Trim(), StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(f.Area)) q = q.Where(e => string.Equals(e.Area, f.Area.Trim(), StringComparison.OrdinalIgnoreCase));
        if (f.From is { } from) q = q.Where(e => DateOnly.FromDateTime(e.OccurredUtc.UtcDateTime) >= from);
        if (f.To is { } to) q = q.Where(e => DateOnly.FromDateTime(e.OccurredUtc.UtcDateTime) <= to);
        return q.OrderByDescending(e => e.OccurredUtc).Take(Math.Clamp(f.Limit, 1, 500)).ToList();
    }
}

/// <summary>
/// Admin pricing configuration (UC-018): effective-dated versions of add-on and fee prices, gift terms, the discount cap, discount
/// eligibility and tier points rates. Saving never changes an earlier version, so confirmed orders keep their price and terms (AC-088).
/// The cap and eligibility are pushed to the live discount rules when their version takes effect; loyalty rates are written as dated
/// rate rows. Authorization is done by the staff guard in the API.
/// </summary>
public sealed class PricingConfigService : IPricingConfigService, IApplicationService
{
    private readonly IPricingConfigRepository _repo;
    private readonly IAuditLog _audit;
    private readonly IDiscountRuleRepository _discounts;
    private readonly ILoyaltyLedgerRepository _loyalty;
    private readonly TimeProvider _time;

    public PricingConfigService(IPricingConfigRepository repo, IAuditLog audit, IDiscountRuleRepository discounts, ILoyaltyLedgerRepository loyalty,
        TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(repo);
        ArgumentNullException.ThrowIfNull(audit);
        ArgumentNullException.ThrowIfNull(discounts);
        ArgumentNullException.ThrowIfNull(loyalty);
        _repo = repo;
        _audit = audit;
        _discounts = discounts;
        _loyalty = loyalty;
        _time = time ?? TimeProvider.System;
    }

    private DateOnly Today => DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime);

    public async Task<PricingConfigView> GetAsync(DateOnly? asOf = null, CancellationToken ct = default)
    {
        var versions = await _repo.ListAsync(ct);
        await ApplyDueAsync(versions, ct);
        var day = asOf ?? Today;
        var active = PricingConfig.ActiveAt(versions, day);
        var snapshot = active is null ? await BaselineAsync(ct) : ToSnapshot(active);
        return new PricingConfigView(snapshot,
            versions.OrderBy(v => v.Version).Select(v => new PricingVersionSummary(v.Version, v.EffectiveFrom, v.CreatedUtc, v.CreatedByStaffId)).ToList());
    }

    public async Task<PricingConfigSnapshot?> GetVersionAsync(int version, CancellationToken ct = default) =>
        (await _repo.ListAsync(ct)).FirstOrDefault(v => v.Version == version) is { } found ? ToSnapshot(found) : null;

    public async Task<PricingConfigResult> SaveAsync(Guid actorStaffId, PricingConfigInput? input, CancellationToken ct = default)
    {
        if (input is null)
            return new PricingConfigResult(PricingConfigOutcome.Invalid, Errors: new Dictionary<string, string> { ["effectiveFrom"] = "Enter the effective date." });

        var today = Today;
        var errors = PricingConfig.Validate(input.EffectiveFrom, today, input.GiftTerms, input.DiscountCapPct, input.AddOnPrices, input.Fees, input.LoyaltyRates);
        var rules = await _discounts.ListAsync(ct);
        if (input.DiscountEligibility is { } elig && elig.Keys.Any(id => rules.All(r => r.Id != id)))
            errors["discountEligibility"] = "Choose existing discount rules.";
        if (errors.Count > 0) return new PricingConfigResult(PricingConfigOutcome.Invalid, Errors: errors);

        var versions = await _repo.ListAsync(ct);
        var latest = versions.OrderByDescending(v => v.Version).FirstOrDefault();
        var before = latest is null ? await BaselineAsync(ct) : ToSnapshot(latest);

        var rates = new Dictionary<string, decimal>(before.LoyaltyRates);
        foreach (var r in input.LoyaltyRates ?? new Dictionary<string, decimal>()) rates[r.Key] = r.Value;
        if (!PricingConfig.IsRateOrdered(rates))
            return new PricingConfigResult(PricingConfigOutcome.RateOrder,
                Errors: new Dictionary<string, string> { ["loyaltyRates"] = "A higher tier cannot earn fewer points than a lower tier." });

        var eligibility = new Dictionary<Guid, bool>(before.DiscountEligibility);
        foreach (var e in input.DiscountEligibility ?? new Dictionary<Guid, bool>()) eligibility[e.Key] = e.Value;

        var next = PricingConfig.Create(
            (latest?.Version ?? 0) + 1,
            input.EffectiveFrom!.Value,
            _time.GetUtcNow(),
            actorStaffId,
            input.GiftTerms ?? before.GiftTerms,
            input.DiscountCapPct ?? before.DiscountCapPct,
            input.AddOnPrices ?? before.AddOnPrices,
            input.Fees ?? before.Fees,
            eligibility,
            rates);

        await _repo.AddAsync(next, ct);
        var after = ToSnapshot(next);

        var (action, beforeText, afterText) = Describe(before, after, rules);
        var auditId = await _audit.RecordAsync(actorStaffId, AuditEntry.AreaPricing, action, beforeText, afterText, ct);

        await WriteLoyaltyRatesAsync(before.LoyaltyRates, rates, next.EffectiveFrom, ct);
        await ApplyDueAsync(versions.Append(next).ToList(), ct);
        return new PricingConfigResult(PricingConfigOutcome.Ok, after, auditId);
    }

    /// <summary>Pushes the cap and rule eligibility of the version in force today to the live discount rules, only where they differ.</summary>
    private async Task ApplyDueAsync(IReadOnlyList<PricingConfig> versions, CancellationToken ct)
    {
        if (PricingConfig.ActiveAt(versions, Today) is not { } active) return;

        var cap = await _discounts.GetCapAsync(ct);
        if (cap.MaxDiscountPct != active.DiscountCapPct)
        {
            cap.Set(active.DiscountCapPct);
            await _discounts.SaveCapAsync(cap, ct);
        }

        var eligibility = active.Eligibility;
        if (eligibility.Count == 0) return;
        foreach (var id in eligibility.Keys)
        {
            if (await _discounts.FindAsync(id, ct) is not { } rule || rule.Active == eligibility[id]) continue;
            rule.Update(rule.Name, rule.Type, rule.Value, rule.MinCount, rule.ValidFrom, rule.ValidTo, rule.Priority, eligibility[id]);
            await _discounts.SaveAsync(rule, ct);
        }
    }

    /// <summary>Adds a dated rate row for each tier whose rate changed; earlier completions keep the rate they earned at (AC-054).</summary>
    private async Task WriteLoyaltyRatesAsync(IReadOnlyDictionary<string, decimal> before, IReadOnlyDictionary<string, decimal> after, DateOnly effective, CancellationToken ct)
    {
        var now = _time.GetUtcNow();
        var start = new DateTimeOffset(effective.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var from = start > now ? start : now;
        foreach (var tier in LoyaltyRules.TierOrder)
            if (after.TryGetValue(tier, out var rate) && before.GetValueOrDefault(tier) != rate)
                await _loyalty.AddRateAsync(LoyaltyRate.Create(tier, rate, from), ct);
    }

    private async Task<PricingConfigSnapshot> BaselineAsync(CancellationToken ct)
    {
        var rules = await _discounts.ListAsync(ct);
        var rates = await _loyalty.ListRatesAsync(ct);
        var now = _time.GetUtcNow();
        return new PricingConfigSnapshot(0, null, "", (await _discounts.GetCapAsync(ct)).MaxDiscountPct,
            new Dictionary<Guid, long>(), new Dictionary<string, long>(),
            rules.ToDictionary(r => r.Id, r => r.Active),
            LoyaltyRules.TierOrder.ToDictionary(t => t, t => LoyaltyRules.RateAt(rates, t, now)),
            null);
    }

    private static PricingConfigSnapshot ToSnapshot(PricingConfig c) =>
        new(c.Version, c.EffectiveFrom, c.GiftTerms, c.DiscountCapPct, c.AddOnPrices, c.Fees, c.Eligibility, c.LoyaltyRates, c.CreatedUtc);

    /// <summary>Audit text (AC-089): the version change plus every changed value, before and after. The action names the single area changed, else the version.</summary>
    private static (string Action, string Before, string After) Describe(PricingConfigSnapshot b, PricingConfigSnapshot a, IReadOnlyList<Domain.Pricing.DiscountRule> rules)
    {
        var labels = new List<string>();
        var beforeParts = new List<string> { $"v{b.Version}" };
        var afterParts = new List<string> { $"v{a.Version} (eff. {a.EffectiveFrom:yyyy-MM-dd})" };

        void Add(string label, string was, string now)
        {
            labels.Add(label);
            beforeParts.Add($"{label}: {was}");
            afterParts.Add($"{label}: {now}");
        }

        if (a.DiscountCapPct != b.DiscountCapPct) Add("Discount cap", Pct(b.DiscountCapPct), Pct(a.DiscountCapPct));
        if (a.GiftTerms != b.GiftTerms) Add("Gift terms", Quote(b.GiftTerms), Quote(a.GiftTerms));
        if (!a.AddOnPrices.OrderBy(k => k.Key).SequenceEqual(b.AddOnPrices.OrderBy(k => k.Key)))
            Add("Add-on prices", Join(b.AddOnPrices, (k, v) => $"{k:D}={Money(v)}"), Join(a.AddOnPrices, (k, v) => $"{k:D}={Money(v)}"));
        if (!a.Fees.OrderBy(k => k.Key, StringComparer.Ordinal).SequenceEqual(b.Fees.OrderBy(k => k.Key, StringComparer.Ordinal)))
            Add("Fees", Join(b.Fees, (k, v) => $"{k}={Money(v)}"), Join(a.Fees, (k, v) => $"{k}={Money(v)}"));
        var changedRules = a.DiscountEligibility.Where(e => b.DiscountEligibility.GetValueOrDefault(e.Key, !e.Value) != e.Value).ToList();
        if (changedRules.Count > 0)
            Add("Discount eligibility",
                string.Join(", ", changedRules.Select(e => $"{RuleName(rules, e.Key)}={(b.DiscountEligibility.GetValueOrDefault(e.Key, !e.Value) ? "eligible" : "not eligible")}")),
                string.Join(", ", changedRules.Select(e => $"{RuleName(rules, e.Key)}={(e.Value ? "eligible" : "not eligible")}")));
        var changedTiers = LoyaltyRules.TierOrder.Where(t => a.LoyaltyRates.GetValueOrDefault(t) != b.LoyaltyRates.GetValueOrDefault(t)).ToList();
        if (changedTiers.Count > 0)
            Add("Loyalty rates", string.Join(", ", changedTiers.Select(t => $"{t}={b.LoyaltyRates.GetValueOrDefault(t).ToString("0.####", CultureInfo.InvariantCulture)}")),
                string.Join(", ", changedTiers.Select(t => $"{t}={a.LoyaltyRates.GetValueOrDefault(t).ToString("0.####", CultureInfo.InvariantCulture)}")));

        var action = labels.Count == 1 ? labels[0] : $"Pricing config v{a.Version}";
        return (action, string.Join("; ", beforeParts), string.Join("; ", afterParts));
    }

    private static string RuleName(IReadOnlyList<Domain.Pricing.DiscountRule> rules, Guid id) => rules.FirstOrDefault(r => r.Id == id)?.Name ?? id.ToString("D");
    private static string Pct(decimal v) => v.ToString("0.##", CultureInfo.InvariantCulture) + "%";
    private static string Quote(string s) => s.Length == 0 ? "(none)" : s;
    private static string Money(long minor) => (minor / 100m).ToString("0.00", CultureInfo.InvariantCulture);
    private static string Join<TKey, TValue>(IReadOnlyDictionary<TKey, TValue> d, Func<TKey, TValue, string> f) where TKey : notnull =>
        d.Count == 0 ? "(none)" : string.Join(", ", d.OrderBy(k => k.Key).Select(k => f(k.Key, k.Value)));
}
