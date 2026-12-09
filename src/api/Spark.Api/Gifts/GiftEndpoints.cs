using Spark.Api.Cart;
using Spark.Api.Endpoints;
using Spark.Application.Cart;
using Spark.Application.Customers;
using Spark.Application.Gifts;
using Spark.Application.Pricing;

namespace Spark.Api.Gifts;

/// <summary>
/// Gifting a package (contract cart-checkout v2, UC-011). Customer session required.
/// <c>GET /me/gifts/terms</c> returns the restrictions and the "non-refundable once sent" terms to show before payment (AC-063);
/// <c>POST /gifts</c> stores the gift with its package selection, recipient email, message and send date, requires
/// <c>termsAccepted: true</c> and adds the gift to the cart (AC-062). Money is <c>{ amount, minor, currency }</c>.
/// </summary>
public sealed class GiftEndpoints : IEndpointModule
{
    public sealed record GiftBody(
        Guid? PackageId, string? Scope, Guid? TierId, int? Rooms, List<Guid>? RoomTypes, List<Guid>? Areas, List<CartEndpoints.AddOnBody>? AddOns,
        string? RecipientEmail, string? RecipientName, string? Message, DateOnly? SendDate, bool? TermsAccepted);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapGet("/me/gifts/terms", async (HttpContext http, ICustomerProfileService profiles, IGiftService svc, CancellationToken ct) =>
        {
            if (await Account(http, profiles, ct) is null) return Unauthenticated();
            var t = await svc.GetTermsAsync(ct);
            return Results.Ok(new
            {
                version = t.Version,
                nonRefundable = t.NonRefundable,
                terms = t.Terms,
                restrictions = t.Restrictions,
                serviceAreas = t.ServiceAreas.Select(a => new { name = a.Name, postalCodes = a.PostalCodes }),
                earliestSendDate = t.EarliestSendDate,
                latestSendDate = t.LatestSendDate,
            });
        });

        app.MapPost("/gifts", async (GiftBody? body, HttpContext http, ICustomerProfileService profiles, IGiftService svc, CancellationToken ct) =>
            await Account(http, profiles, ct) is not { } account ? Unauthenticated() : ToResult(await svc.CreateAsync(account, ToSpec(body), ct)));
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

    private static GiftSpec? ToSpec(GiftBody? b) => b is null ? null : new GiftSpec(
        new CartLineSpec(b.PackageId, b.Scope, b.TierId, b.Rooms, b.RoomTypes, b.Areas,
            b.AddOns?.Select(a => new QuoteAddOnRequest(a?.AddOnId, a?.Qty)).ToList(), null, null),
        b.RecipientEmail, b.RecipientName, b.Message, b.SendDate, b.TermsAccepted);

    private static object Money(long minor) => new { amount = minor / 100m, minor, currency = "USD" };

    private static IResult ToResult(GiftResult r) => r.Outcome switch
    {
        GiftOutcome.Ok => Results.Json(new
        {
            id = r.Gift!.Id,
            cartLineId = r.Gift.CartLineId,
            status = r.Gift.Status,
            packageId = r.Gift.PackageId,
            packageName = r.Gift.PackageName,
            scope = r.Gift.Scope,
            tierId = r.Gift.TierId,
            rooms = r.Gift.Rooms,
            recipientEmail = r.Gift.RecipientEmail,
            message = r.Gift.Message,
            sendDate = r.Gift.SendDate,
            termsAccepted = r.Gift.TermsAccepted,
            termsVersion = r.Gift.TermsVersion,
            price = Money(r.Cart!.Groups.SelectMany(g => g.Lines).First(l => l.Id == r.Gift.CartLineId).PriceMinor),
            cartLineCount = r.Cart.LineCount,
        }, statusCode: StatusCodes.Status201Created),
        GiftOutcome.NotFound => Results.Json(new { code = r.Code ?? "NOT_FOUND", message = r.Message ?? "Not found." }, statusCode: StatusCodes.Status404NotFound),
        GiftOutcome.Invalid => Results.Json(new { code = "VALIDATION_FAILED", message = "Check the highlighted fields.", errors = r.Errors }, statusCode: StatusCodes.Status400BadRequest),
        _ => Results.Json(new { code = r.Code ?? "REJECTED", message = r.Message ?? "We could not add that gift." }, statusCode: StatusCodes.Status422UnprocessableEntity),
    };
}
