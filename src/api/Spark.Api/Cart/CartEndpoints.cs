using Spark.Api.Endpoints;
using Spark.Application.Cart;
using Spark.Application.Customers;
using Spark.Application.Pricing;

namespace Spark.Api.Cart;

/// <summary>
/// The single cart (contract cart-checkout v2, UC-010). Customer session required.
/// <c>GET /me/cart?groupBy=home|recipient</c> returns the grouped lines with subtotals, discounts and totals;
/// <c>POST/PUT/DELETE /me/cart/lines[/{id}]</c> add, edit and remove a line and answer with the updated cart. Retired or
/// out-of-window packages are returned with <c>available:false</c>, a reason and a replacement hint and are left out of the totals.
/// Money is <c>{ amount, minor, currency }</c>.
/// </summary>
public sealed class CartEndpoints : IEndpointModule
{
    public sealed record AddOnBody(Guid? AddOnId, int? Qty);

    public sealed record LineBody(
        Guid? PackageId, string? Scope, Guid? TierId, int? Rooms, List<Guid>? RoomTypes, List<Guid>? Areas, List<AddOnBody>? AddOns,
        Guid? HomeId, string? RecipientName);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapGet("/me/cart", async (string? groupBy, HttpContext http, ICustomerProfileService profiles, ICartService svc, CancellationToken ct) =>
            await Account(http, profiles, ct) is not { } account ? Unauthenticated() : ToResult(await svc.GetAsync(account, groupBy, ct), false));

        app.MapPost("/me/cart/lines", async (LineBody? body, string? groupBy, HttpContext http, ICustomerProfileService profiles, ICartService svc, CancellationToken ct) =>
            await Account(http, profiles, ct) is not { } account ? Unauthenticated() : ToResult(await svc.AddAsync(account, ToSpec(body), groupBy, ct), true));

        app.MapPut("/me/cart/lines/{id:guid}", async (Guid id, LineBody? body, string? groupBy, HttpContext http, ICustomerProfileService profiles, ICartService svc, CancellationToken ct) =>
            await Account(http, profiles, ct) is not { } account ? Unauthenticated() : ToResult(await svc.UpdateAsync(account, id, ToSpec(body), groupBy, ct), false));

        app.MapDelete("/me/cart/lines/{id:guid}", async (Guid id, string? groupBy, HttpContext http, ICustomerProfileService profiles, ICartService svc, CancellationToken ct) =>
            await Account(http, profiles, ct) is not { } account ? Unauthenticated() : ToResult(await svc.RemoveAsync(account, id, groupBy, ct), false));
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

    private static CartLineSpec? ToSpec(LineBody? b) => b is null ? null : new CartLineSpec(
        b.PackageId, b.Scope, b.TierId, b.Rooms, b.RoomTypes, b.Areas,
        b.AddOns?.Select(a => new QuoteAddOnRequest(a?.AddOnId, a?.Qty)).ToList(), b.HomeId, b.RecipientName);

    private static IResult ToResult(CartResult r, bool created) => r.Outcome switch
    {
        CartOutcome.Ok => created
            ? Results.Json(ToDto(r), statusCode: StatusCodes.Status201Created)
            : Results.Ok(ToDto(r)),
        CartOutcome.NotFound => Results.Json(new { code = r.Code ?? "NOT_FOUND", message = r.Message ?? "Not found." }, statusCode: StatusCodes.Status404NotFound),
        CartOutcome.Invalid => Results.Json(new { code = "VALIDATION_FAILED", message = "Check the highlighted fields.", errors = r.Errors }, statusCode: StatusCodes.Status400BadRequest),
        _ => Results.Json(new { code = r.Code ?? "REJECTED", message = r.Message ?? "We could not add that to your cart." }, statusCode: StatusCodes.Status422UnprocessableEntity),
    };

    private static object Money(long minor) => new { amount = minor / 100m, minor, currency = "USD" };

    private static object ToDto(CartResult r)
    {
        var c = r.Cart!;
        return new
        {
            lineId = r.LineId,
            groupBy = c.GroupBy,
            groups = c.Groups.Select(g => new { key = g.Key, kind = g.Kind, label = g.Label, subtotal = Money(g.SubtotalMinor), lines = g.Lines.Select(ToDto) }),
            lineCount = c.LineCount,
            unavailableCount = c.UnavailableCount,
            subtotal = Money(c.SubtotalMinor),
            discounts = c.Discounts.Select(d => new { ruleId = d.RuleId, name = d.Name, type = d.Type, percent = d.Percent, savings = Money(d.Savings), appliedTo = d.AppliedTo }),
            discountTotal = Money(c.DiscountTotalMinor),
            cap = new { maxDiscountPct = c.CapPct, amount = Money(c.CapMinor) },
            capApplied = c.CapApplied,
            totalDue = Money(c.TotalDueMinor),
        };
    }

    private static object ToDto(CartLineView l) => new
    {
        id = l.Id, packageId = l.PackageId, packageName = l.PackageName, season = l.Season, year = l.Year,
        scope = l.Scope, parts = l.Parts, tierId = l.TierId, tier = l.Tier, rooms = l.Rooms,
        roomTypes = l.RoomTypes.Select(x => new { id = x.Id, name = x.Name }),
        areas = l.Areas.Select(x => new { id = x.Id, name = x.Name }),
        addOns = l.AddOns.Select(a => new { addOnId = a.AddOnId, name = a.Name, qty = a.Qty }),
        homeId = l.HomeId, homeLabel = l.HomeLabel, recipientName = l.Recipient,
        price = Money(l.PriceMinor), available = l.Available,
        unavailable = l.Available ? null : new { code = l.UnavailableCode, message = l.UnavailableMessage, replacementHint = l.ReplacementHint },
    };
}
