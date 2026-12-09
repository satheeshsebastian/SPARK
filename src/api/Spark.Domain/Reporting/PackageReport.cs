namespace Spark.Domain.Reporting;

/// <summary>How the package report groups bookings (contract admin v2).</summary>
public static class PackageGrouping
{
    public const string Package = "package";
    public const string Part = "part";
    public const string Tier = "tier";

    /// <summary>The grouping for a request value (default package); null when it is not one.</summary>
    public static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? Package : value.Trim().ToLowerInvariant() switch
    {
        Package => Package,
        Part => Part,
        Tier => Tier,
        _ => null,
    };
}

/// <summary>
/// One row of the package report: bookings split by part (Interior, Exterior, both), revenue net of refunds, and the extra-room and add-on
/// revenue as separate columns (they are part of revenue, shown on their own, AC-097).
/// </summary>
public sealed record PackageRow(
    string Key, string Label, int Bookings, int InteriorBookings, int ExteriorBookings, int BothBookings, long RevenueMinor, long AddOnRevenueMinor,
    long ExtraRoomRevenueMinor);

/// <summary>The package report of a range; totals equal the headline revenue and bookings of the same range.</summary>
public sealed record PackageReport(string GroupBy, IReadOnlyList<PackageRow> Rows, PackageRow Totals)
{
    /// <summary>Builds the report from facts. Retired packages appear because the snapshot, not the live catalog, is the source.</summary>
    public static PackageReport Build(string groupBy, IEnumerable<ReportFact> facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        Func<ReportFact, (string, string)> group = groupBy switch
        {
            PackageGrouping.Part => f => (f.Scope, PartLabel(f.Scope)),
            PackageGrouping.Tier => f => (f.Tier, TierLabel(f.Tier)),
            _ => f => (f.PackageId.ToString("N"), f.PackageName),
        };
        var list = facts.ToList();
        var rows = list.GroupBy(f => group(f).Item1).Select(g => ToRow(g.Key, group(g.First()).Item2, g))
            .OrderByDescending(r => r.RevenueMinor).ThenBy(r => r.Label, StringComparer.Ordinal).ToList();
        return new PackageReport(groupBy, rows, ToRow("total", "Total", list));
    }

    public static string PartLabel(string scope) => scope switch { "INTERIOR" => "Interior", "EXTERIOR" => "Exterior", "BOTH" => "Both", _ => scope };

    public static string TierLabel(string tier) => tier.Length == 0 ? tier : char.ToUpperInvariant(tier[0]) + tier[1..].ToLowerInvariant();

    private static PackageRow ToRow(string key, string label, IEnumerable<ReportFact> facts)
    {
        var f = facts.ToList();
        return new PackageRow(
            key, label, f.Sum(x => x.Bookings), f.Where(x => x.Scope == "INTERIOR").Sum(x => x.Bookings), f.Where(x => x.Scope == "EXTERIOR").Sum(x => x.Bookings),
            f.Where(x => x.Scope == "BOTH").Sum(x => x.Bookings), f.Sum(x => x.NetMinor), f.Sum(x => x.AddOnMinor), f.Sum(x => x.ExtraRoomMinor));
    }
}
