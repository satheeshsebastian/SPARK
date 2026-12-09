using Spark.Api.Endpoints;
using Spark.Application.Checkout;
using Spark.Application.Customers;

namespace Spark.Api.Checkout;

/// <summary>
/// Checkout validation (contract cart-checkout v2, UC-013). Customer session required.
/// <c>POST /checkout/validate</c> re-validates availability, dates, package status, prices, promotions and sales tax on the server and
/// answers 200 with the itemized summary; <c>409 PRICE_CHANGED</c> with the changes and the new quote when something differs from the
/// validation the customer saw (<c>previousValidationId</c>); <c>503 TAX_UNAVAILABLE</c> when the tax service fails (nothing is stored);
/// <c>422</c> when the cart cannot be checked out. Money is <c>{ amount, minor, currency }</c>.
/// </summary>
public sealed class CheckoutValidationEndpoints : IEndpointModule
{
    public sealed record ValidateBody(Guid? PreviousValidationId, int? PointsToApply, bool? AcceptSchedule);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapPost("/checkout/validate", async (ValidateBody? body, HttpContext http, ICustomerProfileService profiles, ICheckoutValidationService svc, CancellationToken ct) =>
        {
            var header = http.Request.Headers.Authorization.ToString();
            var account = header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                ? await profiles.AuthenticateAsync(header["Bearer ".Length..].Trim(), ct)
                : null;
            if (account is not { } id)
                return Results.Json(new { code = "UNAUTHENTICATED", message = "Sign in to continue." }, statusCode: StatusCodes.Status401Unauthorized);
            var r = await svc.ValidateAsync(id, body is null ? null : new CheckoutValidationRequest(body.PreviousValidationId, body.PointsToApply, body.AcceptSchedule), ct);
            return ToResult(r);
        });
    }

    private static IResult ToResult(CheckoutResult r) => r.Outcome switch
    {
        CheckoutOutcome.Ok => Results.Ok(ToDto(r.Summary!)),
        CheckoutOutcome.PriceChanged => Results.Json(new
        {
            code = r.Code, message = r.Message,
            changes = r.Changes!.Select(c => new { kind = c.Kind, message = c.Message, from = c.From, to = c.To }),
            quote = ToDto(r.Summary!),
        }, statusCode: StatusCodes.Status409Conflict),
        CheckoutOutcome.TaxUnavailable => Results.Json(new { code = r.Code, message = r.Message, retryable = true }, statusCode: StatusCodes.Status503ServiceUnavailable),
        CheckoutOutcome.Invalid => Results.Json(new { code = "VALIDATION_FAILED", message = "Check the highlighted fields.", errors = r.Errors }, statusCode: StatusCodes.Status400BadRequest),
        _ => Results.Json(new { code = r.Code ?? "REJECTED", message = r.Message ?? "We could not check out this cart." }, statusCode: StatusCodes.Status422UnprocessableEntity),
    };

    private static object Money(long minor) => new { amount = minor / 100m, minor, currency = "USD" };

    private static object ToDto(CheckoutSummary s) => new
    {
        validationId = s.ValidationId, validatedUtc = s.ValidatedUtc, expiresUtc = s.ExpiresUtc,
        lines = s.Lines.Select(l => new
        {
            lineId = l.LineId, packageName = l.PackageName, season = l.Season, year = l.Year, scope = l.Scope, tier = l.Tier,
            description = l.Description, homeLabel = l.HomeLabel, recipientName = l.Recipient, serviceDate = l.ServiceDate,
            items = l.Items.Select(i => new { kind = i.Kind, label = i.Label, qty = i.Qty, amount = Money(i.AmountMinor) }),
            price = Money(l.PriceMinor),
        }),
        subtotal = Money(s.SubtotalMinor),
        discounts = s.Discounts.Select(d => new { ruleId = d.RuleId, name = d.Name, percent = d.Percent, savings = Money(d.SavingsMinor), capApplied = d.CapApplied }),
        discountTotal = Money(s.DiscountTotalMinor), capApplied = s.CapApplied, capPct = s.CapPct,
        points = new { applied = s.PointsApplied, value = Money(s.PointsValueMinor), balance = s.PointsBalance },
        fees = Money(s.FeesMinor),
        tax = new { amount = Money(s.Tax.TotalMinor), rate = s.Tax.Rate, jurisdiction = s.Tax.Jurisdiction, label = s.Tax.Label },
        totalDue = Money(s.TotalDueMinor),
        schedule = new
        {
            required = s.Schedule.Required, accepted = s.Schedule.Accepted, renewalTerms = s.Schedule.RenewalTerms,
            installments = s.Schedule.Installments.Select(i => new { label = i.Label, season = i.Season, year = i.Year, amount = Money(i.AmountMinor) }),
        },
    };
}
