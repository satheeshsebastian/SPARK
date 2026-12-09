using Spark.Api.Authorization;
using Spark.Api.Endpoints;
using Spark.Application.Authorization;
using Spark.Application.Customers;
using Spark.Application.Operations;
using Spark.Domain.Authorization;

namespace Spark.Api.Operations;

/// <summary>
/// Location staff operations (contract admin v2 and orders v2, UC-019). Under <c>/staff</c> the US-003 guard authenticates and scopes every call
/// (deny by default): <c>GET /staff/bookings</c>, <c>GET /staff/orders[/{id}]</c> (crew managers get masked contact data and no money, AC-094),
/// <c>POST /staff/orders/{id}/status</c> (AC-091), <c>POST /staff/orders/{id}/refund</c> (admins only; 422 GIFT_NON_REFUNDABLE for sent gifts, AC-093),
/// <c>GET/PUT /staff/capacity</c> (overbooking blocked 409, AC-090) and the specialty quote queue. Customers use
/// <c>GET /bookings/capacity-check</c> (409 CAPACITY_FULL with other dates) and <c>GET /me/orders/{id}/tracking</c>.
/// </summary>
public sealed class BookingEndpoints : IEndpointModule
{
    public sealed record StatusBody(string? Status, string? Note);

    public sealed record RefundBody(long? AmountMinor, string? Reason);

    public sealed record CapacityBody(Guid? LocationId, string? PostalCode, DateOnly? Date, int? Capacity);

    public sealed record QuoteBody(long? AmountMinor);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapGet("/staff/bookings", async (Guid? locationId, HttpContext http, IBookingService svc, CancellationToken ct) =>
        {
            var r = await svc.ListBookingsAsync(Principal(http), locationId, ct);
            return r.Outcome == OpsOutcome.Ok ? Results.Ok(new { items = r.Value!.Select(ToBooking) }) : Failure(r.Outcome, r.Errors, r.Message);
        }).RequireStaffPermission(StaffPermission.ViewBookings);

        app.MapGet("/staff/orders", async (Guid? locationId, HttpContext http, IBookingService svc, CancellationToken ct) =>
        {
            var r = await svc.ListBookingsAsync(Principal(http), locationId, ct);
            return r.Outcome == OpsOutcome.Ok ? Results.Ok(new { items = r.Value!.Select(ToBooking) }) : Failure(r.Outcome, r.Errors, r.Message);
        }).RequireStaffPermission(StaffPermission.ViewBookings);

        app.MapGet("/staff/orders/{id:guid}", async (Guid id, HttpContext http, IBookingService svc, CancellationToken ct) =>
        {
            var r = await svc.GetOrderAsync(Principal(http), id, ct);
            if (r.Outcome != OpsOutcome.Ok) return Failure(r.Outcome, r.Errors, r.Message);
            var o = r.Value!;
            return Results.Ok(new
            {
                order = ToBooking(o.Summary),
                lines = o.Lines.Select(l => new { description = l.Description, tier = l.Tier, scope = l.Scope, price = Money(l.PriceMinor), total = Money(l.TotalMinor), items = l.Items }),
                refunded = Money(o.RefundedMinor), refundable = Money(o.RefundableMinor), giftSent = o.GiftSent,
                refunds = o.Refunds.Select(x => new { id = x.Id, amount = Money(x.AmountMinor), reason = x.Reason, at = x.AtUtc }),
                openRequests = o.OpenRequests,
            });
        }).RequireStaffPermission(StaffPermission.ViewBookings);

        app.MapPost("/staff/orders/{id:guid}/status", async (Guid id, StatusBody? body, HttpContext http, IBookingService svc, CancellationToken ct) =>
        {
            var r = await svc.UpdateStatusAsync(Principal(http), id, body is null ? null : new StatusInput(body.Status, body.Note), ct);
            return r.Outcome == OpsOutcome.Ok ? Results.Ok(ToStatus(r.Value!)) : Failure(r.Outcome, r.Errors, r.Message);
        }).RequireStaffPermission(StaffPermission.UpdateOrderStatus);

        app.MapPost("/staff/orders/{id:guid}/refund", async (Guid id, RefundBody? body, HttpContext http, IBookingService svc, CancellationToken ct) =>
        {
            var r = await svc.RefundAsync(Principal(http), id, body is null ? null : new RefundInput(body.AmountMinor, body.Reason), ct);
            if (r.Outcome != OpsOutcome.Ok) return Failure(r.Outcome, r.Errors, r.Message);
            var v = r.Value!;
            return Results.Json(new
            {
                refund = new { id = v.Refund.Id, orderNumber = v.Refund.OrderNumber, amount = Money(v.Refund.AmountMinor), reason = v.Refund.Reason, at = v.Refund.AtUtc },
                refunded = Money(v.RefundedMinor), refundable = Money(v.RefundableMinor), auditEntryId = v.AuditEntryId,
                loyalty = new { reversedPoints = v.LoyaltyReversedPoints, restoredPoints = v.LoyaltyRestoredPoints },
            }, statusCode: StatusCodes.Status201Created);
        }).RequireStaffPermission(StaffPermission.IssueRefunds);

        app.MapGet("/staff/capacity", async (Guid? locationId, DateOnly? from, int? days, HttpContext http, IBookingService svc, CancellationToken ct) =>
        {
            if (locationId is null) return Failure(OpsOutcome.Invalid, new Dictionary<string, string> { ["locationId"] = "Choose a location." }, null);
            var r = await svc.GetCapacityAsync(Principal(http), locationId.Value, from, days, ct);
            return r.Outcome == OpsOutcome.Ok ? Results.Ok(ToGrid(r.Value!)) : Failure(r.Outcome, r.Errors, r.Message);
        }).RequireStaffPermission(StaffPermission.SetCapacity);

        app.MapPut("/staff/capacity", async (CapacityBody? body, HttpContext http, IBookingService svc, CancellationToken ct) =>
        {
            var r = await svc.SetCapacityAsync(Principal(http), body is null ? null : new CapacityInput(body.LocationId, body.PostalCode, body.Date, body.Capacity), ct);
            return r.Outcome == OpsOutcome.Ok ? Results.Ok(ToGrid(r.Value!)) : Failure(r.Outcome, r.Errors, r.Message);
        }).RequireStaffPermission(StaffPermission.SetCapacity);

        app.MapGet("/staff/specialty-requests", async (Guid? locationId, HttpContext http, IBookingService svc, CancellationToken ct) =>
        {
            var r = await svc.ListSpecialtyAsync(Principal(http), locationId, ct);
            return r.Outcome == OpsOutcome.Ok ? Results.Ok(new { items = r.Value!.Select(ToSpecialty) }) : Failure(r.Outcome, r.Errors, r.Message);
        }).RequireStaffPermission(StaffPermission.ViewBookings);

        app.MapPost("/staff/specialty-requests/{id:guid}/quote", async (Guid id, QuoteBody? body, HttpContext http, IBookingService svc, CancellationToken ct) =>
        {
            var r = await svc.QuoteSpecialtyAsync(Principal(http), id, body?.AmountMinor, ct);
            return r.Outcome == OpsOutcome.Ok ? Results.Ok(ToSpecialty(r.Value!)) : Failure(r.Outcome, r.Errors, r.Message);
        }).RequireStaffPermission(StaffPermission.UpdateOrderStatus);

        app.MapGet("/bookings/capacity-check", async (string? postalCode, DateOnly? date, IBookingService svc, CancellationToken ct) =>
        {
            if (date is null || string.IsNullOrWhiteSpace(postalCode))
                return Failure(OpsOutcome.Invalid, new Dictionary<string, string> { ["date"] = "Choose a date and a ZIP code." }, null);
            var c = await svc.CheckCapacityAsync(postalCode, date.Value, ct);
            if (c is null) return Results.NotFound(new { code = "NOT_SERVICEABLE", message = "We do not serve that ZIP code yet." });
            var body = new { allowed = c.Allowed, locationId = c.LocationId, locationName = c.LocationName, capacity = c.Capacity, booked = c.Booked, alternateDates = c.AlternateDates };
            return c.Allowed
                ? Results.Ok(body)
                : Results.Json(new
                {
                    code = "CAPACITY_FULL", message = "That date is full. Choose another date.", body.allowed, body.locationId, body.locationName,
                    body.capacity, body.booked, body.alternateDates,
                }, statusCode: StatusCodes.Status409Conflict);
        }).AllowAnonymous();

        app.MapGet("/me/orders/{id:guid}/tracking", async (Guid id, HttpContext http, ICustomerProfileService profiles, IBookingService svc, CancellationToken ct) =>
        {
            var header = http.Request.Headers.Authorization.ToString();
            var account = header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                ? await profiles.AuthenticateAsync(header["Bearer ".Length..].Trim(), ct)
                : null;
            if (account is not { } a)
                return Results.Json(new { code = "UNAUTHENTICATED", message = "Sign in to continue." }, statusCode: StatusCodes.Status401Unauthorized);
            var s = await svc.GetTrackingAsync(a, id, ct);
            return s is null
                ? Results.Json(new { code = "ORDER_NOT_FOUND", message = "We could not find that order." }, statusCode: StatusCodes.Status404NotFound)
                : Results.Ok(ToStatus(s));
        });
    }

    private static StaffPrincipal Principal(HttpContext http) => (StaffPrincipal)http.Items[StaffAuthorizationExtensions.PrincipalItemKey]!;

    private static object? Money(long? minor) => minor is { } m ? new { amount = m / 100m, minor = m, currency = "USD" } : null;

    private static IResult Failure(OpsOutcome outcome, IReadOnlyDictionary<string, string>? errors, string? message) => outcome switch
    {
        OpsOutcome.Forbidden => Results.Json(new { code = "FORBIDDEN", message = "You do not have permission to do this." }, statusCode: StatusCodes.Status403Forbidden),
        OpsOutcome.NotFound => Results.Json(new { code = "NOT_FOUND", message = message ?? "We could not find that." }, statusCode: StatusCodes.Status404NotFound),
        OpsOutcome.GiftNonRefundable => Results.Json(new { code = "GIFT_NON_REFUNDABLE", message }, statusCode: StatusCodes.Status422UnprocessableEntity),
        OpsOutcome.CapacityConflict => Results.Json(new { code = "CAPACITY_BELOW_BOOKED", message }, statusCode: StatusCodes.Status409Conflict),
        _ => Results.Json(new { code = "VALIDATION_FAILED", message = "Check the highlighted fields.", errors }, statusCode: StatusCodes.Status400BadRequest),
    };

    private static object ToStatus(StatusView s) => new { status = s.Status, label = s.Label, note = s.Note, updatedUtc = s.UpdatedUtc };

    private static object ToBooking(BookingView b) => new
    {
        orderId = b.OrderId, orderNumber = b.OrderNumber, locationId = b.LocationId, locationName = b.LocationName,
        customer = new { name = b.CustomerName, phone = b.Phone, email = b.Email, masked = b.ContactMasked },
        home = b.Home, address = b.Address, packageAndScope = b.PackageAndScope, serviceDate = b.ServiceDate, status = b.Status, staffNote = b.StaffNote,
        items = b.Items, total = Money(b.TotalMinor), isGift = b.IsGift,
    };

    private static object ToGrid(CapacityGrid g) => new
    {
        locationId = g.LocationId, locationName = g.LocationName,
        rows = g.Rows.Select(r => new { postalCode = r.PostalCode, cells = r.Cells.Select(c => new { date = c.Date, booked = c.Booked, capacity = c.Capacity, full = c.Full }) }),
    };

    private static object ToSpecialty(SpecialtyView s) => new
    {
        id = s.Id, reference = s.Reference, customer = s.Customer, what = s.What, detail = s.Detail, status = s.Status, quote = Money(s.QuoteMinor),
        locationId = s.LocationId, locationName = s.LocationName,
    };
}
