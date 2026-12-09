using Spark.Application.AdminCatalog;
using Spark.Application.Customers;
using Spark.Application.Packages;
using Spark.Domain.AdminCatalog;
using Spark.Domain.Packages;
using Spark.Domain.Plans;

namespace Spark.Application.Plans;

/// <summary>One requested plan line: a season of a year with the package chosen for it.</summary>
public sealed record PlanLineSelection(string? Season, int? Year, Guid? PackageId);

public enum PlanLineOutcome
{
    Ok,
    /// <summary>Malformed input (field errors).</summary>
    Invalid,
    /// <summary>The home, plan line or package does not exist for this customer.</summary>
    NotFound,
    /// <summary>A business rule rejected the selection; <see cref="PlanLineResult.Code"/> and <see cref="PlanLineResult.Message"/> say why.</summary>
    Rejected,
    /// <summary>The home, season and year are already in the plan.</summary>
    Duplicate,
}

public sealed record PlanLineResult(
    PlanLineOutcome Outcome,
    IReadOnlyList<PlanLine>? Lines = null,
    IReadOnlyDictionary<string, string>? Errors = null,
    string? Code = null,
    string? Message = null,
    int? Index = null);

public interface IPlanLineRepository
{
    Task<IReadOnlyList<PlanLine>> ListAsync(Guid accountId, Guid planId, CancellationToken ct = default);
    Task<PlanLine?> FindAsync(Guid accountId, Guid planId, Guid lineId, CancellationToken ct = default);
    Task AddRangeAsync(IReadOnlyList<PlanLine> lines, CancellationToken ct = default);
    Task SaveAsync(PlanLine line, CancellationToken ct = default);
    Task RemoveAsync(PlanLine line, CancellationToken ct = default);
}

public interface IPlanLineService
{
    Task<IReadOnlyList<PlanLine>> ListAsync(Guid accountId, Guid planId, CancellationToken ct = default);

    /// <summary>Adds one line per selection for one of the caller's homes; all or nothing (AC-032, AC-033, AC-034).</summary>
    Task<PlanLineResult> AddAsync(Guid accountId, Guid planId, Guid? homeId, IReadOnlyList<PlanLineSelection>? selections, CancellationToken ct = default);

    /// <summary>Chooses another package for an existing line, validated against the line's season and year.</summary>
    Task<PlanLineResult> ChangePackageAsync(Guid accountId, Guid planId, Guid lineId, Guid? packageId, CancellationToken ct = default);

    Task<bool> RemoveAsync(Guid accountId, Guid planId, Guid lineId, CancellationToken ct = default);
}

/// <summary>
/// Seasonal plan builder (UC-005; AC-032..AC-034). Reuses the home lookup (US-004), season windows (US-010) and
/// published packages (US-009); ownership is enforced by always scoping to the authenticated account.
/// </summary>
public sealed class PlanLineService : IPlanLineService, IApplicationService
{
    public const int MaxSelections = 20;

    private readonly IPlanLineRepository _lines;
    private readonly ICustomerProfileService _profiles;
    private readonly ISeasonService _seasons;
    private readonly IPackageRepository _packages;
    private readonly TimeProvider _time;

    public PlanLineService(IPlanLineRepository lines, ICustomerProfileService profiles, ISeasonService seasons,
        IPackageRepository packages, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(seasons);
        ArgumentNullException.ThrowIfNull(packages);
        _lines = lines;
        _profiles = profiles;
        _seasons = seasons;
        _packages = packages;
        _time = time ?? TimeProvider.System;
    }

    public Task<IReadOnlyList<PlanLine>> ListAsync(Guid accountId, Guid planId, CancellationToken ct = default) =>
        _lines.ListAsync(accountId, planId, ct);

    public async Task<PlanLineResult> AddAsync(Guid accountId, Guid planId, Guid? homeId, IReadOnlyList<PlanLineSelection>? selections, CancellationToken ct = default)
    {
        var errors = new Dictionary<string, string>();
        if (homeId is null || homeId == Guid.Empty) errors["homeId"] = "Choose a home.";
        if (selections is null || selections.Count == 0) errors["selections"] = "Choose at least one season.";
        else if (selections.Count > MaxSelections) errors["selections"] = $"Add at most {MaxSelections} seasons at a time.";
        else
            for (var i = 0; i < selections.Count; i++)
            {
                foreach (var (k, v) in PlanLine.Validate(selections[i].Season, selections[i].Year)) errors[$"selections[{i}].{k}"] = v;
                if (selections[i].PackageId is null || selections[i].PackageId == Guid.Empty) errors[$"selections[{i}].packageId"] = "Choose a package.";
            }
        if (errors.Count > 0) return new PlanLineResult(PlanLineOutcome.Invalid, Errors: errors);

        var home = await _profiles.GetHomeAsync(accountId, homeId!.Value, ct);
        if (home.Outcome != CustomerOutcome.Ok) return new PlanLineResult(PlanLineOutcome.NotFound, Code: "HOME_NOT_FOUND", Message: "We could not find that home.");

        var existing = await _lines.ListAsync(accountId, planId, ct);
        var storefront = await _seasons.StorefrontAsync(ct);
        var now = _time.GetUtcNow();
        var seen = new HashSet<(string, int)>(existing.Where(l => l.HomeId == homeId).Select(l => (l.Season, l.Year)));
        var created = new List<PlanLine>();

        for (var i = 0; i < selections!.Count; i++)
        {
            var sel = selections[i];
            var season = sel.Season!;
            var year = sel.Year!.Value;
            if (!seen.Add((season, year)))
                return new PlanLineResult(PlanLineOutcome.Duplicate, Code: "DUPLICATE_LINE", Message: $"{season} {year} is already in this plan for this home.", Index: i);

            var rejection = await CheckAsync(season, year, sel.PackageId!.Value, storefront, ct);
            if (rejection.Failure is { } f) return f with { Index = i };
            created.Add(PlanLine.Create(planId, accountId, homeId.Value, season, year, sel.PackageId.Value, rejection.Package!.Name, now));
        }

        await _lines.AddRangeAsync(created, ct);
        return new PlanLineResult(PlanLineOutcome.Ok, created);
    }

    public async Task<PlanLineResult> ChangePackageAsync(Guid accountId, Guid planId, Guid lineId, Guid? packageId, CancellationToken ct = default)
    {
        if (packageId is null || packageId == Guid.Empty)
            return new PlanLineResult(PlanLineOutcome.Invalid, Errors: new Dictionary<string, string> { ["packageId"] = "Choose a package." });
        var line = await _lines.FindAsync(accountId, planId, lineId, ct);
        if (line is null) return new PlanLineResult(PlanLineOutcome.NotFound, Code: "NOT_FOUND", Message: "We could not find that plan line.");

        var check = await CheckAsync(line.Season, line.Year, packageId.Value, await _seasons.StorefrontAsync(ct), ct, checkSeason: false);
        if (check.Failure is { } f) return f;
        line.ChoosePackage(packageId.Value, check.Package!.Name);
        await _lines.SaveAsync(line, ct);
        return new PlanLineResult(PlanLineOutcome.Ok, [line]);
    }

    public async Task<bool> RemoveAsync(Guid accountId, Guid planId, Guid lineId, CancellationToken ct = default)
    {
        var line = await _lines.FindAsync(accountId, planId, lineId, ct);
        if (line is null) return false;
        await _lines.RemoveAsync(line, ct);
        return true;
    }

    private sealed record Check(PlanLineResult? Failure, Package? Package);

    /// <summary>The season must be inside its booking window (AC-032); the package must be published, of that collection and inside its own window (AC-034).</summary>
    private async Task<Check> CheckAsync(string season, int year, Guid packageId, IReadOnlyList<SeasonAvailabilityView> storefront,
        CancellationToken ct, bool checkSeason = true)
    {
        if (checkSeason)
        {
            var view = storefront.FirstOrDefault(v => v.Season.Collection == season && v.Season.Year == year);
            if (view is null)
                return Fail("SEASON_NOT_OPEN", $"{season} {year} is not scheduled for booking yet.");
            if (view.Availability != SeasonAvailability.Open)
                return Fail("SEASON_NOT_OPEN", view.Availability == SeasonAvailability.Upcoming
                    ? $"{season} {year} opens for booking on {view.Season.BookingOpens:yyyy-MM-dd}."
                    : $"Booking for {season} {year} closed on {view.Season.BookingCloses:yyyy-MM-dd}.");
        }

        var package = await _packages.FindAsync(packageId, ct);
        if (package is null || !package.IsOrderable)
            return Fail("PACKAGE_NOT_AVAILABLE", "This package is not published, so it cannot be added to a plan.");
        if (!string.Equals(package.Collection, season, StringComparison.Ordinal))
            return Fail("PACKAGE_WRONG_COLLECTION", $"{package.Name} belongs to the {package.Collection} collection, not {season}.");

        var window = package.SeasonWindowId is { } wid ? storefront.FirstOrDefault(v => v.Season.Id == wid) : null;
        if (window is null || window.Season.Collection != package.Collection)
            return Fail("PACKAGE_OUT_OF_WINDOW", $"{package.Name} has no seasonal booking window, so it cannot be booked.");
        if (window.Availability != SeasonAvailability.Open)
            return Fail("PACKAGE_OUT_OF_WINDOW", $"{package.Name} can only be booked from {window.Season.BookingOpens:yyyy-MM-dd} to {window.Season.BookingCloses:yyyy-MM-dd}.");
        return new Check(null, package);

        static Check Fail(string code, string message) =>
            new(new PlanLineResult(PlanLineOutcome.Rejected, Code: code, Message: message), null);
    }
}
