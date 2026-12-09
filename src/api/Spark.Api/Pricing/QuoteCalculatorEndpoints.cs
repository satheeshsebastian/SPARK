using Spark.Api.Endpoints;
using Spark.Application.Customers;
using Spark.Application.Pricing;
using Spark.Domain.Pricing;

namespace Spark.Api.Pricing;

/// <summary>
/// Package quote (contract pricing v2, UC-008): <c>POST /pricing/quote</c> prices a selection on the server and
/// <c>GET /pricing/quote/{id}</c> returns a stored quote. Requires a customer session; money is returned as
/// <c>{ amount, minor, currency }</c> (minor units are authoritative). 422 codes follow the contract
/// (<c>PART_REQUIRED</c>, <c>ROOMS_BELOW_DEFAULT</c>, <c>ROOMS_ABOVE_MAX</c>, <c>ADDON_NOT_ALLOWED</c>, <c>PACKAGE_NOT_AVAILABLE</c>)
/// plus <c>ADDON_ABOVE_MAX</c>.
/// </summary>
public sealed class QuoteCalculatorEndpoints : IEndpointModule
{
    public sealed record AddOnBody(Guid? AddOnId, int? Qty);

    public sealed record LineBody(Guid? PackageId, string? Scope, Guid? TierId, int? Rooms, List<Guid>? RoomTypes, List<Guid>? Areas, List<AddOnBody>? AddOns);

    public sealed record QuoteBody(List<LineBody>? Lines);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapPost("/pricing/quote", async (QuoteBody? body, HttpContext http, ICustomerProfileService profiles, IQuoteCalculatorService svc, CancellationToken ct) =>
        {
            if (await Account(http, profiles, ct) is not { } account) return Unauthenticated();
            var request = body is null ? null : new QuoteRequest(body.Lines?.Select(l => new QuoteLineRequest(
                l.PackageId, l.Scope, l.TierId, l.Rooms, l.RoomTypes, l.Areas, l.AddOns?.Select(a => new QuoteAddOnRequest(a?.AddOnId, a?.Qty)).ToList())).ToList());
            return ToResult(await svc.QuoteAsync(account, request, ct));
        });

        app.MapGet("/pricing/quote/{quoteId}", async (string quoteId, HttpContext http, ICustomerProfileService profiles, IQuoteCalculatorService svc, CancellationToken ct) =>
        {
            if (await Account(http, profiles, ct) is not { } account) return Unauthenticated();
            return await svc.GetAsync(account, quoteId, ct) is { } result
                ? ToResult(result)
                : Results.Json(new { code = "NOT_FOUND", message = "We could not find that quote." }, statusCode: StatusCodes.Status404NotFound);
        });
    }

    private static async Task<Guid?> Account(HttpContext http, ICustomerProfileService profiles, CancellationToken ct)
    {
        var header = http.Request.Headers.Authorization.ToString();
        return header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? await profiles.AuthenticateAsync(header["Bearer ".Length..].Trim(), ct)
            : null;
    }

    private static IResult Unauthenticated() =>
        Results.Json(new { code = "UNAUTHENTICATED", message = "Sign in to continue." }, statusCode: StatusCodes.Status401Unauthorized);

    private static IResult ToResult(QuoteResult r) => r.Outcome switch
    {
        QuoteOutcome.Ok => Results.Ok(ToDto(r.Quote!, r.Lines ?? [])),
        QuoteOutcome.Invalid => Results.Json(new { code = "VALIDATION_FAILED", message = "Check the highlighted fields.", errors = r.Errors }, statusCode: StatusCodes.Status400BadRequest),
        _ => Results.Json(new { code = r.Code, message = r.Message }, statusCode: StatusCodes.Status422UnprocessableEntity),
    };

    private static object Money(long minor) => new { amount = minor / 100m, minor, currency = PackageQuote.UsdCurrency };

    private static object ToDto(PackageQuote q, IReadOnlyList<QuoteLine> lines) => new
    {
        quoteId = q.Id,
        currency = q.Currency,
        configVersion = q.ConfigVersion,
        expiresAt = q.ExpiresUtc,
        lines = lines.Select(l => new
        {
            lineId = l.LineId,
            packageId = l.PackageId,
            package = l.Package,
            tierId = l.TierId,
            tier = l.Tier,
            parts = PartsOf(l),
            addOns = l.AddOns.Select(a => new { addOnId = a.AddOnId, name = a.Name, qty = a.Qty, unitPrice = Money(a.UnitPrice), total = Money(a.Total) }),
            unconfirmed = Array.Empty<object>(),
            subtotal = Money(l.Subtotal),
        }),
        discounts = Array.Empty<object>(),
        capApplied = false,
        points = new { redeemed = 0, toEarn = 0 },
        taxes = Array.Empty<object>(),
        fees = Array.Empty<object>(),
        subtotal = Money(q.SubtotalMinor),
        totalDue = Money(q.TotalDueMinor),
        paymentOptions = Array.Empty<object>(),
    };

    private static List<object> PartsOf(QuoteLine l)
    {
        var parts = new List<object>();
        if (l.Interior is { } i)
            parts.Add(new
            {
                kind = "INTERIOR",
                @base = Money(i.Base),
                rooms = i.Rooms,
                includedRooms = i.IncludedRooms,
                extraRooms = i.ExtraRooms,
                extraRoomPrice = Money(i.ExtraRoomPrice),
                extraRoomsTotal = Money(i.ExtraRoomsTotal),
                total = Money(i.Total),
            });
        if (l.Exterior is { } e)
            parts.Add(new
            {
                kind = "EXTERIOR",
                @base = Money(e.Base),
                optionalAreas = e.OptionalAreas.Select(a => new { areaId = a.AreaId, name = a.Name, price = Money(a.Price) }),
                total = Money(e.Total),
            });
        return parts;
    }
}
