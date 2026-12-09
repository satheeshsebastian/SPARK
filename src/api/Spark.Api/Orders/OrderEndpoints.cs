using Spark.Api.Endpoints;
using Spark.Application.Customers;
using Spark.Application.Orders;
using Spark.Domain.Orders;

namespace Spark.Api.Orders;

/// <summary>
/// Customer orders (contract orders v2, UC-014). Customer session required. <c>GET /me/orders</c> lists orders with status and booking summary,
/// <c>GET /me/orders/{id}</c> returns the order with its immutable snapshot, and <c>POST /me/orders/{id}/change-requests</c>
/// <c>{type: CHANGE|CANCEL, reason, requestedDate?}</c> creates an OPEN request and leaves the order unchanged.
/// </summary>
public sealed class OrderEndpoints : IEndpointModule
{
    public sealed record ChangeRequestBody(string? Type, string? Reason, string? RequestedDate);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapGet("/me/orders", async (HttpContext http, ICustomerProfileService profiles, IOrderService svc, CancellationToken ct) =>
        {
            if (await Authenticate(http, profiles, ct) is not { } account) return Unauthenticated();
            var orders = await svc.ListAsync(account, ct);
            return Results.Ok(new { items = orders.Select(ToSummary) });
        });

        app.MapGet("/me/orders/{id:guid}", async (Guid id, HttpContext http, ICustomerProfileService profiles, IOrderService svc, CancellationToken ct) =>
        {
            if (await Authenticate(http, profiles, ct) is not { } account) return Unauthenticated();
            var r = await svc.GetAsync(account, id, ct);
            if (r.Outcome != OrderOutcome.Ok) return NotFound(r.Message);
            var d = r.Value!;
            return Results.Ok(new
            {
                summary = ToSummary(d.Summary), payMode = d.PayMode, installmentCount = d.InstallmentCount, amountPaidNow = Money(d.AmountPaidNowMinor),
                total = Money(d.Summary.TotalMinor), snapshot = d.Snapshot, requests = d.Requests.Select(ToRequest),
            });
        });

        app.MapPost("/me/orders/{id:guid}/change-requests", async (
            Guid id, ChangeRequestBody? body, HttpContext http, ICustomerProfileService profiles, IOrderService svc, CancellationToken ct) =>
        {
            if (await Authenticate(http, profiles, ct) is not { } account) return Unauthenticated();
            var r = await svc.RequestChangeAsync(account, id, body is null ? null : new CreateChangeRequestInput(body.Type, body.Reason, body.RequestedDate), ct);
            return r.Outcome switch
            {
                OrderOutcome.Ok => Results.Json(new { request = ToRequest(r.Value!), message = r.Message }, statusCode: StatusCodes.Status201Created),
                OrderOutcome.Invalid => Results.Json(new { code = "VALIDATION_FAILED", message = "Check the highlighted fields.", errors = r.Errors }, statusCode: StatusCodes.Status400BadRequest),
                _ => NotFound(r.Message),
            };
        });
    }

    private static async Task<Guid?> Authenticate(HttpContext http, ICustomerProfileService profiles, CancellationToken ct)
    {
        var header = http.Request.Headers.Authorization.ToString();
        return header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? await profiles.AuthenticateAsync(header["Bearer ".Length..].Trim(), ct)
            : null;
    }

    private static IResult Unauthenticated() =>
        Results.Json(new { code = "UNAUTHENTICATED", message = "Sign in to continue." }, statusCode: StatusCodes.Status401Unauthorized);

    private static IResult NotFound(string? message) =>
        Results.Json(new { code = "ORDER_NOT_FOUND", message = message ?? "We could not find that order." }, statusCode: StatusCodes.Status404NotFound);

    private static object Money(long minor) => new { amount = minor / 100m, minor, currency = "USD" };

    private static object ToSummary(OrderSummaryView o) => new
    {
        id = o.Id, orderNumber = o.OrderNumber, placedUtc = o.PlacedUtc, status = o.Status, total = Money(o.TotalMinor), plan = o.Plan,
        bookingSummary = o.BookingSummary, openRequestNumber = o.OpenRequestNumber,
    };

    private static object ToRequest(ChangeRequestView r) => new
    {
        id = r.Id, number = r.Number, orderId = r.OrderId, type = r.Type, status = r.Status, reason = r.Reason, requestedDate = r.RequestedDate,
        createdUtc = r.CreatedUtc, locationId = r.LocationId, locationName = r.LocationName,
    };
}
