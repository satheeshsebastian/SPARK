using Spark.Application.AdminCatalog;
using Spark.Application.Packages;
using Spark.Application.Plans;
using Spark.Domain.Pricing;

namespace Spark.Application.Pricing;

public enum DiscountOutcomeKind { Ok, Invalid, NotFound }

public sealed record DiscountRuleInput(string? Name, string? Type, decimal? Value, int? MinCount, DateOnly? ValidFrom, DateOnly? ValidTo, int? Priority, bool? Active = null);

public sealed record DiscountRuleResult(DiscountOutcomeKind Outcome, DiscountRule? Rule = null, IReadOnlyDictionary<string, string>? Errors = null);

public sealed record DiscountCapResult(DiscountOutcomeKind Outcome, decimal MaxDiscountPct = 0, IReadOnlyDictionary<string, string>? Errors = null);

/// <summary>Request of the discount-applied price summary: an existing quote, or lines to price now; an optional plan lets homes, seasons and years come from the plan.</summary>
public sealed record PricingSummaryRequest(string? QuoteId, QuoteRequest? Quote, Guid? PlanId);

public enum SummaryOutcome { Ok, Invalid, NotFound, Rejected }

/// <summary>The quote as priced plus the applied discounts, the cap and the total due after discounts (all minor units).</summary>
public sealed record PricingSummaryResult(
    SummaryOutcome Outcome,
    PackageQuote? Quote = null,
    IReadOnlyList<QuoteLine>? Lines = null,
    DiscountOutcome? Discounts = null,
    IReadOnlyDictionary<string, string>? Errors = null,
    string? Code = null,
    string? Message = null);

public interface IDiscountRuleRepository
{
    Task<IReadOnlyList<DiscountRule>> ListAsync(CancellationToken ct = default);
    Task<DiscountRule?> FindAsync(Guid id, CancellationToken ct = default);
    Task AddAsync(DiscountRule rule, CancellationToken ct = default);
    Task SaveAsync(DiscountRule rule, CancellationToken ct = default);
    /// <summary>The global cap; the default (30 percent) until staff change it.</summary>
    Task<DiscountCap> GetCapAsync(CancellationToken ct = default);
    Task SaveCapAsync(DiscountCap cap, CancellationToken ct = default);
    /// <summary>Orders the customer has already completed; first-time rules apply only when this is zero.</summary>
    Task<int> PriorOrderCountAsync(Guid accountId, CancellationToken ct = default);
}

public interface IDiscountRuleService
{
    Task<IReadOnlyList<DiscountRule>> ListAsync(CancellationToken ct = default);
    Task<DiscountRuleResult> CreateAsync(DiscountRuleInput? input, CancellationToken ct = default);
    Task<DiscountRuleResult> UpdateAsync(Guid id, DiscountRuleInput? input, CancellationToken ct = default);
    Task<decimal> GetCapAsync(CancellationToken ct = default);
    Task<DiscountCapResult> SetCapAsync(decimal? maxDiscountPct, CancellationToken ct = default);

    /// <summary>Quote plus discounts for the customer's cart (AC-046..AC-049). The same method serves the storefront and the assistant (AC-048).</summary>
    Task<PricingSummaryResult> SummarizeAsync(Guid accountId, PricingSummaryRequest? request, CancellationToken ct = default);
}

/// <summary>
/// Discount rules, the global cap and the discount-applied price summary (UC-008). It composes the quote calculator (US-014) and the
/// pure <see cref="DiscountEngine"/>; the stored quote is never altered. Authorization of rule changes is done by the staff guard in the API.
/// </summary>
public sealed class DiscountRuleService : IDiscountRuleService, IApplicationService
{
    private readonly IDiscountRuleRepository _rules;
    private readonly IQuoteCalculatorService _quotes;
    private readonly IPackageRepository _packages;
    private readonly ISeasonRepository _seasons;
    private readonly IPlanLineRepository _planLines;
    private readonly TimeProvider _time;

    public DiscountRuleService(IDiscountRuleRepository rules, IQuoteCalculatorService quotes, IPackageRepository packages,
        ISeasonRepository seasons, IPlanLineRepository planLines, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(quotes);
        ArgumentNullException.ThrowIfNull(packages);
        ArgumentNullException.ThrowIfNull(seasons);
        ArgumentNullException.ThrowIfNull(planLines);
        _rules = rules;
        _quotes = quotes;
        _packages = packages;
        _seasons = seasons;
        _planLines = planLines;
        _time = time ?? TimeProvider.System;
    }

    public async Task<IReadOnlyList<DiscountRule>> ListAsync(CancellationToken ct = default) =>
        (await _rules.ListAsync(ct)).OrderBy(r => r.Priority).ThenBy(r => r.Name, StringComparer.Ordinal).ToList();

    public async Task<DiscountRuleResult> CreateAsync(DiscountRuleInput? input, CancellationToken ct = default)
    {
        var errors = Validate(input);
        if (errors.Count > 0) return new DiscountRuleResult(DiscountOutcomeKind.Invalid, Errors: errors);
        DiscountRule.TryParseType(input!.Type, out var type);
        var rule = DiscountRule.Create(input.Name!, type, input.Value!.Value, input.MinCount, input.ValidFrom!.Value, input.ValidTo!.Value, input.Priority!.Value);
        await _rules.AddAsync(rule, ct);
        return new DiscountRuleResult(DiscountOutcomeKind.Ok, rule);
    }

    public async Task<DiscountRuleResult> UpdateAsync(Guid id, DiscountRuleInput? input, CancellationToken ct = default)
    {
        if (await _rules.FindAsync(id, ct) is not { } rule) return new DiscountRuleResult(DiscountOutcomeKind.NotFound);
        var errors = Validate(input);
        if (errors.Count > 0) return new DiscountRuleResult(DiscountOutcomeKind.Invalid, Errors: errors);
        DiscountRule.TryParseType(input!.Type, out var type);
        rule.Update(input.Name!, type, input.Value!.Value, input.MinCount, input.ValidFrom!.Value, input.ValidTo!.Value, input.Priority!.Value, input.Active ?? rule.Active);
        await _rules.SaveAsync(rule, ct);
        return new DiscountRuleResult(DiscountOutcomeKind.Ok, rule);
    }

    public async Task<decimal> GetCapAsync(CancellationToken ct = default) => (await _rules.GetCapAsync(ct)).MaxDiscountPct;

    public async Task<DiscountCapResult> SetCapAsync(decimal? maxDiscountPct, CancellationToken ct = default)
    {
        if (!DiscountCap.IsValid(maxDiscountPct))
            return new DiscountCapResult(DiscountOutcomeKind.Invalid, Errors: new Dictionary<string, string> { ["maxDiscountPct"] = "Enter a percentage from 0 to 100 with at most two decimals." });
        var cap = await _rules.GetCapAsync(ct);
        cap.Set(maxDiscountPct!.Value);
        await _rules.SaveCapAsync(cap, ct);
        return new DiscountCapResult(DiscountOutcomeKind.Ok, cap.MaxDiscountPct);
    }

    public async Task<PricingSummaryResult> SummarizeAsync(Guid accountId, PricingSummaryRequest? request, CancellationToken ct = default)
    {
        var hasId = !string.IsNullOrWhiteSpace(request?.QuoteId);
        if (request is null || hasId == (request.Quote is not null))
            return new PricingSummaryResult(SummaryOutcome.Invalid, Errors: new Dictionary<string, string> { ["quoteId"] = "Send either a quote id or the lines to price." });

        QuoteResult quote;
        if (hasId)
        {
            if (await _quotes.GetAsync(accountId, request.QuoteId, ct) is not { } found) return new PricingSummaryResult(SummaryOutcome.NotFound);
            quote = found;
        }
        else quote = await _quotes.QuoteAsync(accountId, request.Quote, ct);

        if (quote.Outcome == QuoteOutcome.Invalid) return new PricingSummaryResult(SummaryOutcome.Invalid, Errors: quote.Errors);
        if (quote.Outcome == QuoteOutcome.Rejected) return new PricingSummaryResult(SummaryOutcome.Rejected, Code: quote.Code, Message: quote.Message);

        var lines = quote.Lines ?? [];
        var today = DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime);
        var context = await BuildContextAsync(accountId, request.PlanId, lines, today, ct);
        var discounts = DiscountEngine.Apply(lines.Select(l => new DiscountLine(l.LineId, l.Subtotal)).ToList(),
            await _rules.ListAsync(ct), await GetCapAsync(ct), context);
        return new PricingSummaryResult(SummaryOutcome.Ok, quote.Quote, lines, discounts);
    }

    /// <summary>Seasons, years and homes of the cart: from the customer's own plan lines when a plan is given, else from the packages' season windows (one home).</summary>
    private async Task<DiscountContext> BuildContextAsync(Guid accountId, Guid? planId, IReadOnlyList<QuoteLine> lines, DateOnly today, CancellationToken ct)
    {
        var prior = await _rules.PriorOrderCountAsync(accountId, ct);
        var packageIds = lines.Select(l => l.PackageId).ToHashSet();

        if (planId is { } plan && plan != Guid.Empty)
        {
            var planned = (await _planLines.ListAsync(accountId, plan, ct)).Where(l => packageIds.Contains(l.PackageId)).ToList();
            if (planned.Count > 0)
                return new DiscountContext(today, prior,
                    planned.Select(l => l.Season.ToUpperInvariant() + l.Year).Distinct().Count(),
                    planned.Select(l => l.Year).Distinct().Count(),
                    planned.Select(l => l.HomeId).Distinct().Count());
        }

        var seasons = new HashSet<(string, int)>();
        foreach (var id in packageIds)
        {
            if (await _packages.FindAsync(id, ct) is not { SeasonWindowId: { } windowId }) continue;
            if (await _seasons.FindAsync(windowId, ct) is { } s) seasons.Add((s.Collection.ToUpperInvariant(), s.Year));
        }
        return new DiscountContext(today, prior, seasons.Count, seasons.Select(s => s.Item2).Distinct().Count(), 1);
    }

    private static IReadOnlyDictionary<string, string> Validate(DiscountRuleInput? i) =>
        i is null
            ? new Dictionary<string, string> { ["name"] = "Enter a name." }
            : DiscountRule.Validate(i.Name, i.Type, i.Value, i.MinCount, i.ValidFrom, i.ValidTo, i.Priority);
}
