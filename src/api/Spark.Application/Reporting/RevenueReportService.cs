using Spark.Application.Authorization;
using Spark.Application.Locations;
using Spark.Application.Operations;
using Spark.Domain.Authorization;
using Spark.Domain.Customers;
using Spark.Domain.Gifts;
using Spark.Domain.Locations;
using Spark.Domain.Loyalty;
using Spark.Domain.Operations;
using Spark.Domain.Orders;
using Spark.Domain.Reporting;

namespace Spark.Application.Reporting;

/// <summary>A report request: a date range (default the last 30 days), an optional location and, for the revenue report, an optional season.</summary>
public sealed record RevenueReportRequest(DateOnly? From, DateOnly? To, Guid? LocationId, string? Season);

/// <summary>Loyalty activity of the range: points earned, redeemed, reversed by refunds and restored.</summary>
public sealed record LoyaltyActivity(int EarnedPoints, int RedeemedPoints, int ReversedPoints, int RestoredPoints, int Entries);

public sealed record GiftRedemptionRow(Guid? LocationId, string LocationName, int Redemptions);

/// <summary>Revenue (net of refunds) and confirmed bookings by location and season, with discount, gift and loyalty supporting tables (AC-095, AC-096).</summary>
public sealed record RevenueReportView(
    DateOnly From, DateOnly To, string Scope, long RevenueMinor, long GrossMinor, long RefundsMinor, int Bookings, int Orders, long AverageOrderMinor,
    IReadOnlyList<RevenueRow> ByLocation, IReadOnlyList<RevenueRow> BySeason, IReadOnlyList<DiscountUsage> Discounts,
    IReadOnlyList<GiftRedemptionRow> GiftRedemptions, LoyaltyActivity Loyalty, bool Empty);

/// <summary>The package report of a range and whether its totals reconcile to the headline revenue and bookings (AC-097).</summary>
public sealed record PackageReportView(
    DateOnly From, DateOnly To, string Scope, PackageReport Report, long HeadlineRevenueMinor, int HeadlineBookings, bool Reconciles, bool Empty);

/// <summary>Reads the data reports are made of. Orders come from <see cref="IBookingRepository"/>; this adds what happened in the range.</summary>
public interface IRevenueReportRepository
{
    /// <summary>Refunds issued from <paramref name="fromUtc"/> (inclusive) to <paramref name="toUtc"/> (exclusive).</summary>
    Task<IReadOnlyList<OrderRefund>> ListRefundsAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct = default);

    /// <summary>Loyalty ledger rows written in the range.</summary>
    Task<IReadOnlyList<LoyaltyEntry>> ListLoyaltyAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct = default);

    /// <summary>Gift redemptions (bookings made by recipients) created in the range.</summary>
    Task<IReadOnlyList<GiftRedemption>> ListGiftRedemptionsAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct = default);
}

public interface IRevenueReportService
{
    Task<OpsResult<RevenueReportView>> GetRevenueAsync(StaffPrincipal staff, RevenueReportRequest? request, CancellationToken ct = default);

    Task<OpsResult<PackageReportView>> GetPackagesAsync(StaffPrincipal staff, string? groupBy, RevenueReportRequest? request, CancellationToken ct = default);
}

/// <summary>
/// Reporting (UC-020, UC-033; AC-095..AC-097). Revenue is order totals confirmed in the range minus refunds issued in the range; bookings are the
/// confirmed snapshot lines. Everything is computed from the immutable order snapshots, so retired packages still appear and every table adds
/// up to the same headline. Location roles see only their locations; crew managers have no financial detail (AC-094) and get 403.
/// </summary>
public sealed class RevenueReportService : IRevenueReportService, IApplicationService
{
    /// <summary>Days covered when no range is requested.</summary>
    public const int DefaultDays = 30;

    private readonly IBookingRepository _orders;
    private readonly IRevenueReportRepository _repo;
    private readonly ILocationRepository _locations;
    private readonly IStaffRoleService _staff;
    private readonly TimeProvider _time;

    public RevenueReportService(IBookingRepository orders, IRevenueReportRepository repo, ILocationRepository locations, IStaffRoleService staff, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(orders);
        ArgumentNullException.ThrowIfNull(repo);
        ArgumentNullException.ThrowIfNull(locations);
        ArgumentNullException.ThrowIfNull(staff);
        _orders = orders;
        _repo = repo;
        _locations = locations;
        _staff = staff;
        _time = time ?? TimeProvider.System;
    }

    private sealed record Loaded(ReportRange Range, string Scope, IReadOnlyList<ReportOrder> Orders, IReadOnlyList<ReportFact> Facts, Func<Guid?, bool> InScope);

    public async Task<OpsResult<RevenueReportView>> GetRevenueAsync(StaffPrincipal staff, RevenueReportRequest? request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(staff);
        var (loaded, failure) = await LoadAsync<RevenueReportView>(staff, request, ct);
        if (loaded is null) return failure!;

        var season = request?.Season?.Trim();
        var facts = loaded.Facts.Where(f => SeasonMatches(f, season)).ToList();
        var ordersInRange = facts.Where(f => f.Bookings > 0).Select(f => f.OrderId).Distinct().Count();
        var revenue = facts.Sum(f => f.NetMinor);
        var bookings = facts.Sum(f => f.Bookings);

        var range = loaded.Range;
        var from = new DateTimeOffset(range.From.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var to = new DateTimeOffset(range.To.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var numbers = loaded.Orders.Select(o => o.OrderNumber).ToHashSet(StringComparer.Ordinal);
        var allScope = staff.Role == StaffRole.CentralAdmin && request?.LocationId is null;
        var loyalty = (await _repo.ListLoyaltyAsync(from, to, ct)).Where(e => allScope || numbers.Contains(e.OrderRef)).ToList();
        var gifts = (await _repo.ListGiftRedemptionsAsync(from, to, ct)).Where(g => loaded.InScope(g.LocationId)).ToList();

        var view = new RevenueReportView(
            range.From, range.To, loaded.Scope, revenue, facts.Sum(f => f.GrossMinor), facts.Sum(f => f.RefundMinor), bookings, ordersInRange,
            ordersInRange == 0 ? 0 : (long)Math.Round(revenue / (decimal)ordersInRange, MidpointRounding.AwayFromZero),
            RevenueReport.GroupBy(facts, f => (f.LocationId?.ToString("N") ?? "unassigned", f.LocationName)),
            RevenueReport.GroupBy(facts, f => (f.SeasonLabel, f.SeasonLabel)),
            RevenueReport.DiscountUsages(loaded.Orders, range, l => SeasonMatches(l, season)),
            gifts.GroupBy(g => g.LocationId).Select(g => new GiftRedemptionRow(g.Key, g.First().LocationName, g.Count())).OrderBy(r => r.LocationName, StringComparer.Ordinal).ToList(),
            new LoyaltyActivity(
                loyalty.Where(e => e.Kind == LoyaltyEntryKind.Earn).Sum(e => e.Points), -loyalty.Where(e => e.Kind == LoyaltyEntryKind.Redeem).Sum(e => e.Points),
                -loyalty.Where(e => e.Kind == LoyaltyEntryKind.Reversal).Sum(e => e.Points), loyalty.Where(e => e.Kind == LoyaltyEntryKind.Restore).Sum(e => e.Points),
                loyalty.Count),
            facts.Count == 0 && gifts.Count == 0 && loyalty.Count == 0);
        return new OpsResult<RevenueReportView>(OpsOutcome.Ok, view);
    }

    public async Task<OpsResult<PackageReportView>> GetPackagesAsync(StaffPrincipal staff, string? groupBy, RevenueReportRequest? request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(staff);
        var grouping = PackageGrouping.Normalize(groupBy);
        if (grouping is null)
            return new OpsResult<PackageReportView>(OpsOutcome.Invalid, Errors: new Dictionary<string, string> { ["groupBy"] = "Group by package, part or tier." });
        var (loaded, failure) = await LoadAsync<PackageReportView>(staff, request, ct);
        if (loaded is null) return failure!;

        var report = PackageReport.Build(grouping, loaded.Facts);
        var byLocation = RevenueReport.GroupBy(loaded.Facts, f => (f.LocationId?.ToString("N") ?? "unassigned", f.LocationName));
        var revenue = byLocation.Sum(r => r.RevenueMinor);
        var bookings = byLocation.Sum(r => r.Bookings);
        return new OpsResult<PackageReportView>(OpsOutcome.Ok, new PackageReportView(
            loaded.Range.From, loaded.Range.To, loaded.Scope, report, revenue, bookings,
            report.Totals.RevenueMinor == revenue && report.Totals.Bookings == bookings, loaded.Facts.Count == 0));
    }

    private async Task<(Loaded? Loaded, OpsResult<T>? Failure)> LoadAsync<T>(StaffPrincipal staff, RevenueReportRequest? request, CancellationToken ct)
    {
        if (_staff.Authorize(staff, [StaffPermission.StaffAccess, StaffPermission.ViewBookings], null) != AccessDecision.Allowed || staff.Role == StaffRole.LocationCrewManager)
            return (null, new OpsResult<T>(OpsOutcome.Forbidden));
        var central = StaffPolicy.Allows(staff.Role, StaffPermission.ViewAllLocations);
        if (request?.LocationId is { } wanted && !central && !staff.LocationIds.Contains(wanted))
            return (null, new OpsResult<T>(OpsOutcome.Forbidden));

        var today = DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime);
        var to = request?.To ?? today;
        var from = request?.From ?? to.AddDays(1 - DefaultDays);
        var errors = ReportRange.Validate(from, to);
        if (errors.Count > 0) return (null, new OpsResult<T>(OpsOutcome.Invalid, Errors: errors));
        var range = new ReportRange(from, to);

        var locations = await _locations.ListAsync(ct);
        bool InScope(Guid? id) => request?.LocationId is { } w ? id == w : central || (id is { } l && staff.LocationIds.Contains(l));
        var scope = request?.LocationId is { } one ? locations.FirstOrDefault(l => l.Id == one)?.Name ?? "Location"
            : central ? "All locations" : staff.LocationIds.Count == 1 ? locations.FirstOrDefault(l => l.Id == staff.LocationIds[0])?.Name ?? "My location" : "My locations";

        var orders = new List<ReportOrder>();
        foreach (var o in await _orders.ListConfirmedOrdersAsync(ct))
        {
            if (OrderSnapshot.FromJson(o.Session.SnapshotJson) is not { } snapshot || o.Session.CompletedUtc is not { } completed) continue;
            var location = LocationOf(o, snapshot, locations);
            if (!InScope(location?.Id)) continue;
            orders.Add(new ReportOrder(o.Session.Id, o.Session.OrderNumber ?? "", location?.Id, location?.Name ?? "Unassigned", completed, o.Session.TotalMinor, snapshot));
        }
        var refunds = await _repo.ListRefundsAsync(
            new DateTimeOffset(range.From.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero), new DateTimeOffset(range.To.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero), ct);
        var facts = RevenueReport.BuildFacts(orders, refunds.Select(r => new ReportRefund(r.OrderId, r.AmountMinor, r.AtUtc)), range);
        return (new Loaded(range, scope, orders, facts, InScope), null);
    }

    private static bool SeasonMatches(ReportFact f, string? season) =>
        string.IsNullOrEmpty(season) || string.Equals(f.Season, season, StringComparison.OrdinalIgnoreCase) || string.Equals(f.SeasonLabel, season, StringComparison.OrdinalIgnoreCase);

    private static bool SeasonMatches(SnapshotLine l, string? season) =>
        string.IsNullOrEmpty(season) || string.Equals(l.Season, season, StringComparison.OrdinalIgnoreCase) || string.Equals($"{l.Season} {l.Year}", season, StringComparison.OrdinalIgnoreCase);

    /// <summary>The location serving the first home of the order that lies in a service area; null when none does.</summary>
    private static Location? LocationOf(OrderSource o, OrderSnapshot snapshot, IReadOnlyList<Location> locations)
    {
        foreach (var line in snapshot.Lines)
            if (line.HomeLabel is { } label && o.Homes.FirstOrDefault(h => HomeName(h) == label) is { } home
                && locations.FirstOrDefault(l => l.PostalCodes.Contains(home.Zip)) is { } location) return location;
        return null;
    }

    private static string HomeName(CustomerHome h) => !string.IsNullOrWhiteSpace(h.Nickname) ? h.Nickname! : $"{h.Street}, {h.City} {h.State}";
}
