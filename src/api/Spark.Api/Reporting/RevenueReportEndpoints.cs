using Spark.Api.Authorization;
using Spark.Api.Endpoints;
using Spark.Application.Authorization;
using Spark.Application.Operations;
using Spark.Application.Reporting;
using Spark.Domain.Authorization;
using Spark.Domain.Reporting;

namespace Spark.Api.Reporting;

/// <summary>
/// Staff reports (contract admin v2, UC-020, UC-033): <c>GET /staff/reports/revenue-bookings?from&amp;to&amp;locationId&amp;season</c> (AC-095, AC-096) and
/// <c>GET /staff/reports/packages?groupBy=package|part|tier&amp;from&amp;to&amp;locationId</c> (AC-097). The US-003 guard authenticates and scopes every call;
/// location roles see only their location and crew managers, who have no financial detail, get 403.
/// </summary>
public sealed class RevenueReportEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapGet("/staff/reports/revenue-bookings", async (DateOnly? from, DateOnly? to, Guid? locationId, string? season, HttpContext http, IRevenueReportService svc, CancellationToken ct) =>
        {
            var r = await svc.GetRevenueAsync(Principal(http), new RevenueReportRequest(from, to, locationId, season), ct);
            return r.Outcome == OpsOutcome.Ok ? Results.Ok(ToRevenue(r.Value!)) : Failure(r);
        }).RequireStaffPermission(StaffPermission.ViewBookings);

        app.MapGet("/staff/reports/packages", async (string? groupBy, DateOnly? from, DateOnly? to, Guid? locationId, HttpContext http, IRevenueReportService svc, CancellationToken ct) =>
        {
            var r = await svc.GetPackagesAsync(Principal(http), groupBy, new RevenueReportRequest(from, to, locationId, null), ct);
            return r.Outcome == OpsOutcome.Ok ? Results.Ok(ToPackages(r.Value!)) : Failure(r);
        }).RequireStaffPermission(StaffPermission.ViewBookings);
    }

    private static StaffPrincipal Principal(HttpContext http) => (StaffPrincipal)http.Items[StaffAuthorizationExtensions.PrincipalItemKey]!;

    private static object Money(long minor) => new { amount = minor / 100m, minor, currency = "USD" };

    private static IResult Failure<T>(OpsResult<T> r) => r.Outcome == OpsOutcome.Forbidden
        ? Results.Json(new { code = "FORBIDDEN", message = "You do not have permission to do this." }, statusCode: StatusCodes.Status403Forbidden)
        : Results.Json(new { code = "VALIDATION_FAILED", message = "Check the highlighted fields.", errors = r.Errors }, statusCode: StatusCodes.Status400BadRequest);

    private static object ToRow(RevenueRow r) => new { key = r.Key, label = r.Label, revenue = Money(r.RevenueMinor), bookings = r.Bookings, gross = Money(r.GrossMinor), refunds = Money(r.RefundMinor) };

    private static object ToRevenue(RevenueReportView v) => new
    {
        from = v.From, to = v.To, scope = v.Scope, empty = v.Empty,
        revenue = Money(v.RevenueMinor), gross = Money(v.GrossMinor), refunds = Money(v.RefundsMinor), bookings = v.Bookings, orders = v.Orders, averageOrder = Money(v.AverageOrderMinor),
        byLocation = v.ByLocation.Select(ToRow), bySeason = v.BySeason.Select(ToRow),
        discounts = v.Discounts.Select(d => new { name = d.Name, uses = d.Uses, amount = Money(d.AmountMinor) }),
        giftRedemptions = v.GiftRedemptions.Select(g => new { locationId = g.LocationId, locationName = g.LocationName, redemptions = g.Redemptions }),
        loyalty = new { earnedPoints = v.Loyalty.EarnedPoints, redeemedPoints = v.Loyalty.RedeemedPoints, reversedPoints = v.Loyalty.ReversedPoints, restoredPoints = v.Loyalty.RestoredPoints, entries = v.Loyalty.Entries },
    };

    private static object ToPackageRow(PackageRow r) => new
    {
        key = r.Key, label = r.Label, bookings = r.Bookings, interiorBookings = r.InteriorBookings, exteriorBookings = r.ExteriorBookings, bothBookings = r.BothBookings,
        revenue = Money(r.RevenueMinor), addOnRevenue = Money(r.AddOnRevenueMinor), extraRoomRevenue = Money(r.ExtraRoomRevenueMinor),
    };

    private static object ToPackages(PackageReportView v) => new
    {
        from = v.From, to = v.To, scope = v.Scope, groupBy = v.Report.GroupBy, empty = v.Empty,
        rows = v.Report.Rows.Select(ToPackageRow), totals = ToPackageRow(v.Report.Totals),
        headline = new { revenue = Money(v.HeadlineRevenueMinor), bookings = v.HeadlineBookings }, reconciles = v.Reconciles,
    };
}
