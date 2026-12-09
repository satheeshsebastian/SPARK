using Spark.Domain.Pricing;

namespace Spark.Application.Pricing;

/// <summary>What the cart looks like to the eligibility rules: how many distinct seasons, years and homes it covers and the prior orders of the customer.</summary>
public sealed record DiscountContext(DateOnly Today, int PriorOrders, int Seasons, int Years, int Homes);

/// <summary>One priced line of the cart as the engine sees it.</summary>
public sealed record DiscountLine(string LineId, long Subtotal);

/// <summary>A discount that applied, with the savings it actually contributes after the cap (minor units).</summary>
public sealed record AppliedDiscount(Guid RuleId, string Name, string Type, decimal Percent, long Savings, IReadOnlyList<string> AppliedTo);

/// <summary>Result of discounting a cart: itemized discounts, the total, the cap in minor units and the "cap applied" flag.</summary>
public sealed record DiscountOutcome(
    long Subtotal, IReadOnlyList<AppliedDiscount> Discounts, long TotalDiscount, decimal CapPct, long CapMinor, bool CapApplied)
{
    public long TotalDue => Subtotal - TotalDiscount;
}

/// <summary>
/// The discount engine (AC-046..AC-049, Q12). Pure and deterministic, so the storefront and the assistant always get the same
/// result for the same cart: only eligible, active and unexpired rules apply, all of them stack on the subtotal, they are taken
/// in ascending priority and the running total never exceeds the cap (a percentage of the subtotal). Money is in minor units
/// and every percentage is rounded down to a whole cent.
/// </summary>
public static class DiscountEngine
{
    public static bool IsEligible(DiscountRule rule, DiscountContext ctx)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(ctx);
        if (!rule.IsWithinValidity(ctx.Today)) return false;
        return rule.Type switch
        {
            DiscountType.FirstTime => ctx.PriorOrders == 0,
            DiscountType.MultiSeason => ctx.Seasons >= rule.MinCount,
            DiscountType.MultiYear => ctx.Years >= rule.MinCount,
            DiscountType.MultiHome => ctx.Homes >= rule.MinCount,
            _ => true,
        };
    }

    public static DiscountOutcome Apply(IReadOnlyList<DiscountLine> lines, IEnumerable<DiscountRule> rules, decimal capPct, DiscountContext ctx)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(rules);
        var subtotal = lines.Sum(l => l.Subtotal);
        var capMinor = Percent(subtotal, capPct);
        var lineIds = lines.Select(l => l.LineId).ToList();

        var remaining = capMinor;
        var raw = 0L;
        var applied = new List<AppliedDiscount>();
        foreach (var rule in rules.Where(r => IsEligible(r, ctx)).OrderBy(r => r.Priority).ThenBy(r => r.Name, StringComparer.Ordinal).ThenBy(r => r.Id))
        {
            var savings = Percent(subtotal, rule.Value);
            if (savings <= 0) continue;
            raw += savings;
            var actual = Math.Min(savings, remaining);
            remaining -= actual;
            applied.Add(new AppliedDiscount(rule.Id, rule.Name, DiscountRule.TypeCode(rule.Type), rule.Value, actual, lineIds));
        }

        return new DiscountOutcome(subtotal, applied, applied.Sum(a => a.Savings), capPct, capMinor, raw > capMinor);
    }

    private static long Percent(long minor, decimal pct) => (long)Math.Floor(minor * pct / 100m);
}
