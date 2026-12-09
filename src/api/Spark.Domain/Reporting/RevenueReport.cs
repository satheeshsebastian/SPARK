using Spark.Domain.Orders;

namespace Spark.Domain.Reporting;

/// <summary>An inclusive date range (UTC dates) of a report.</summary>
public sealed record ReportRange(DateOnly From, DateOnly To)
{
    /// <summary>The longest range a report may span.</summary>
    public const int MaxDays = 3660;

    /// <summary>True when the moment falls on a date inside the range.</summary>
    public bool Contains(DateTimeOffset at)
    {
        var d = DateOnly.FromDateTime(at.UtcDateTime);
        return d >= From && d <= To;
    }

    /// <summary>Field errors for a requested range; empty when valid.</summary>
    public static IReadOnlyDictionary<string, string> Validate(DateOnly from, DateOnly to)
    {
        var e = new Dictionary<string, string>();
        if (from > to) e["to"] = "The end date must be on or after the start date.";
        else if (to.DayNumber - from.DayNumber > MaxDays) e["to"] = "Choose a range of at most ten years.";
        return e;
    }
}

/// <summary>A confirmed order as the report needs it: where it was served, when it was paid, what it totalled and its immutable snapshot.</summary>
public sealed record ReportOrder(
    Guid OrderId, string OrderNumber, Guid? LocationId, string LocationName, DateTimeOffset CompletedUtc, long TotalMinor, OrderSnapshot Snapshot);

/// <summary>A refund against an order.</summary>
public sealed record ReportRefund(Guid OrderId, long AmountMinor, DateTimeOffset AtUtc);

/// <summary>
/// One booking (a snapshot line) with the money allocated to it. <see cref="GrossMinor"/> counts only when the order was confirmed in the
/// range (otherwise 0); <see cref="RefundMinor"/> is the share of refunds issued in the range. Line amounts are allocated from the order total
/// (largest remainder), so facts always add up to the orders and refunds they come from.
/// </summary>
public sealed record ReportFact(
    Guid OrderId, string OrderNumber, Guid? LocationId, string LocationName, Guid PackageId, string PackageName, string Season, int Year, string Tier,
    string Scope, int Bookings, long GrossMinor, long RefundMinor, long AddOnMinor, long ExtraRoomMinor)
{
    /// <summary>Revenue net of refunds.</summary>
    public long NetMinor => GrossMinor - RefundMinor;

    /// <summary>The season as shown, such as "Fall 2026".</summary>
    public string SeasonLabel => $"{Season} {Year}";
}

/// <summary>A discount used by orders of the range.</summary>
public sealed record DiscountUsage(string Name, int Uses, long AmountMinor);

/// <summary>Revenue and bookings of one group (a location or a season).</summary>
public sealed record RevenueRow(string Key, string Label, long RevenueMinor, int Bookings, long GrossMinor, long RefundMinor);

/// <summary>Pure report arithmetic: allocation of order money to bookings and the facts of a range.</summary>
public static class RevenueReport
{
    /// <summary>Splits an amount over weights in proportion, whole minor units that always add up to the amount (largest remainder).</summary>
    public static IReadOnlyList<long> Allocate(long total, IReadOnlyList<long> weights)
    {
        ArgumentNullException.ThrowIfNull(weights);
        if (weights.Count == 0) return [];
        var sum = weights.Sum(w => Math.Max(0, w));
        if (sum == 0)
        {
            var even = new long[weights.Count];
            even[0] = total;
            return even;
        }
        var shares = weights.Select(w => (decimal)total * Math.Max(0, w) / sum).ToList();
        var result = shares.Select(s => (long)Math.Floor(s)).ToArray();
        var left = total - result.Sum();
        foreach (var i in Enumerable.Range(0, shares.Count).OrderByDescending(i => shares[i] - result[i]).ThenBy(i => i).Take((int)Math.Max(0, left)))
            result[i]++;
        return result;
    }

    /// <summary>
    /// The facts of a range: every booking of an order confirmed in the range carries its allocated revenue, every refund issued in the range
    /// reduces the lines of its order. An order outside the range appears only through refunds issued inside it.
    /// </summary>
    public static IReadOnlyList<ReportFact> BuildFacts(IEnumerable<ReportOrder> orders, IEnumerable<ReportRefund> refunds, ReportRange range)
    {
        ArgumentNullException.ThrowIfNull(orders);
        ArgumentNullException.ThrowIfNull(refunds);
        ArgumentNullException.ThrowIfNull(range);
        var refundByOrder = refunds.Where(r => range.Contains(r.AtUtc)).GroupBy(r => r.OrderId).ToDictionary(g => g.Key, g => g.Sum(r => r.AmountMinor));
        var facts = new List<ReportFact>();
        foreach (var o in orders)
        {
            var inRange = range.Contains(o.CompletedUtc);
            var refund = refundByOrder.GetValueOrDefault(o.OrderId);
            if (!inRange && refund == 0) continue;
            var lines = o.Snapshot.Lines;
            if (lines.Count == 0) continue;
            var gross = Allocate(o.TotalMinor, lines.Select(l => l.Total.Minor).ToList());
            var allocated = Allocate(refund, gross);
            for (var i = 0; i < lines.Count; i++)
            {
                var l = lines[i];
                var extra = l.Interior is { } interior ? interior.ExtraRooms * interior.ExtraRoomPrice.Minor : 0;
                facts.Add(new ReportFact(
                    o.OrderId, o.OrderNumber, o.LocationId, o.LocationName, l.PackageId, l.PackageName, l.Season, l.Year, l.Tier, l.Scope,
                    inRange ? 1 : 0, inRange ? gross[i] : 0, allocated[i], inRange ? l.AddOns.Sum(a => a.Total.Minor) : 0, inRange ? extra : 0));
            }
        }
        return facts;
    }

    /// <summary>Revenue (net of refunds) and bookings per group, largest revenue first.</summary>
    public static IReadOnlyList<RevenueRow> GroupBy(IEnumerable<ReportFact> facts, Func<ReportFact, (string Key, string Label)> group)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(group);
        return facts.GroupBy(f => group(f).Key).Select(g => new RevenueRow(
                g.Key, group(g.First()).Label, g.Sum(f => f.NetMinor), g.Sum(f => f.Bookings), g.Sum(f => f.GrossMinor), g.Sum(f => f.RefundMinor)))
            .OrderByDescending(r => r.RevenueMinor).ThenBy(r => r.Label, StringComparer.Ordinal).ToList();
    }

    /// <summary>Discount usage on bookings confirmed in the range, most used first.</summary>
    public static IReadOnlyList<DiscountUsage> DiscountUsages(IEnumerable<ReportOrder> orders, ReportRange range, Func<SnapshotLine, bool>? lineFilter = null) =>
        orders.Where(o => range.Contains(o.CompletedUtc)).SelectMany(o => o.Snapshot.Lines).Where(l => lineFilter?.Invoke(l) ?? true).SelectMany(l => l.Discounts)
            .GroupBy(d => d.Name).Select(g => new DiscountUsage(g.Key, g.Count(), g.Sum(d => d.Amount.Minor)))
            .OrderByDescending(d => d.Uses).ThenBy(d => d.Name, StringComparer.Ordinal).ToList();
}
