namespace Spark.Domain.Plans;

/// <summary>
/// One line of a customer's seasonal plan: one home, one season of one year and the one package chosen for it
/// (UC-005; AC-033). Configuration of scope, tier and rooms is added by the configure story.
/// </summary>
public sealed class PlanLine
{
    public const int MaxPackageNameLength = 200;

    private PlanLine() { }

    public Guid Id { get; private set; }
    /// <summary>The plan this line belongs to (client-generated id, scoped to the owning account).</summary>
    public Guid PlanId { get; private set; }
    public Guid AccountId { get; private set; }
    public Guid HomeId { get; private set; }
    /// <summary>Collection name: Fall, Spring, Christmas or Summer.</summary>
    public string Season { get; private set; } = "";
    public int Year { get; private set; }
    public Guid PackageId { get; private set; }
    /// <summary>Snapshot of the package name at the time it was chosen, so the plan can be listed without the catalog.</summary>
    public string PackageName { get; private set; } = "";
    public DateTimeOffset CreatedUtc { get; private set; }

    /// <summary>Field errors for a season/year pair; empty when valid.</summary>
    public static IReadOnlyDictionary<string, string> Validate(string? season, int? year)
    {
        var e = new Dictionary<string, string>();
        if (season is null || !AdminCatalog.Season.Collections.Contains(season)) e["season"] = "Choose Fall, Spring, Christmas or Summer.";
        if (year is null || year < AdminCatalog.Season.MinYear || year > AdminCatalog.Season.MaxYear)
            e["year"] = $"Year must be between {AdminCatalog.Season.MinYear} and {AdminCatalog.Season.MaxYear}.";
        return e;
    }

    public static PlanLine Create(Guid planId, Guid accountId, Guid homeId, string season, int year, Guid packageId, string packageName, DateTimeOffset now)
    {
        var errors = Validate(season, year);
        if (errors.Count > 0) throw new ArgumentException(string.Join(" ", errors.Values));
        if (planId == Guid.Empty || accountId == Guid.Empty || homeId == Guid.Empty || packageId == Guid.Empty)
            throw new ArgumentException("Plan, account, home and package are required.");
        return new PlanLine
        {
            Id = Guid.NewGuid(), PlanId = planId, AccountId = accountId, HomeId = homeId, Season = season, Year = year,
            PackageId = packageId, PackageName = Clean(packageName), CreatedUtc = now,
        };
    }

    /// <summary>Chooses another package for the same season and year.</summary>
    public void ChoosePackage(Guid packageId, string packageName)
    {
        if (packageId == Guid.Empty) throw new ArgumentException("Package is required.");
        PackageId = packageId;
        PackageName = Clean(packageName);
    }

    private static string Clean(string name)
    {
        var t = name?.Trim() ?? "";
        return t.Length == 0 ? "Package" : t[..Math.Min(t.Length, MaxPackageNameLength)];
    }
}
