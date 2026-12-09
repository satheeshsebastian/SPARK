using Microsoft.Extensions.Configuration;
using Spark.Api.Endpoints;
using Spark.Application.Customers;
using Spark.Application.Payments;
using Spark.Infrastructure.Payments;

namespace Spark.Api.Payments;

/// <summary>
/// Hosted payment sessions (contract cart-checkout v2, UC-013). Customer session required.
/// <c>POST /checkout/sessions</c> <c>{validationId, payMode: FULL|INSTALLMENTS, cadence?, autoRenewOptIn}</c> answers 201 with the session and
/// <c>hostedUrl</c> (the provider page); no card data ever crosses the API (AC-071). <c>GET /checkout/sessions/{id}</c> returns the session
/// and, once CONFIRMED, the order with its immutable snapshot. <c>POST /checkout/sessions/{id}/simulate</c> exists only while
/// <c>Payments:Simulator:Enabled</c> is true (local and test runs) and sends a signed webhook for the simulated provider page.
/// </summary>
public sealed class PaymentSessionEndpoints : IEndpointModule
{
    public sealed record CreateBody(Guid? ValidationId, string? PayMode, string? Cadence, bool? AutoRenewOptIn);

    public sealed record SimulateBody(string? Outcome);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapPost("/checkout/sessions", async (CreateBody? body, HttpContext http, ICustomerProfileService profiles, IPaymentSessionService svc, CancellationToken ct) =>
        {
            if (await Authenticate(http, profiles, ct) is not { } account) return Unauthenticated();
            var r = await svc.CreateAsync(account, body is null ? null : new CreatePaymentSessionRequest(body.ValidationId, body.PayMode, body.Cadence, body.AutoRenewOptIn), ct);
            return ToResult(r, created: true);
        });

        app.MapGet("/checkout/sessions/{id:guid}", async (Guid id, HttpContext http, ICustomerProfileService profiles, IPaymentSessionService svc, CancellationToken ct) =>
        {
            if (await Authenticate(http, profiles, ct) is not { } account) return Unauthenticated();
            return ToResult(await svc.GetAsync(account, id, ct), created: false);
        });

        app.MapPost("/checkout/sessions/{id:guid}/simulate", async (
            Guid id, SimulateBody? body, HttpContext http, IConfiguration config, ICustomerProfileService profiles, IPaymentSessionService svc, CancellationToken ct) =>
        {
            if (!string.Equals(config["Payments:Simulator:Enabled"], "true", StringComparison.OrdinalIgnoreCase)) return Results.NotFound();
            if (await Authenticate(http, profiles, ct) is not { } account) return Unauthenticated();
            var secret = config["Payments:WebhookSecret"];
            if (string.IsNullOrEmpty(secret)) return Results.NotFound();
            var current = await svc.GetAsync(account, id, ct);
            if (current.Outcome != PaymentOutcome.Ok) return ToResult(current, created: false);

            var type = body?.Outcome?.ToLowerInvariant() switch
            {
                "succeeded" => ProviderEventTypes.PaymentSucceeded,
                "failed" => ProviderEventTypes.PaymentFailed,
                "cancelled" => ProviderEventTypes.SessionCancelled,
                _ => null,
            };
            if (type is null)
                return Results.Json(new { code = "VALIDATION_FAILED", message = "Outcome must be succeeded, failed or cancelled." }, statusCode: StatusCodes.Status400BadRequest);
            var payload = System.Text.Json.JsonSerializer.Serialize(new
            {
                id = "evt_sim_" + Guid.NewGuid().ToString("N"), type, session = "cs_sim_" + id.ToString("N"),
                paymentMethod = "pm_sim_" + Guid.NewGuid().ToString("N")[..12],
                reason = type == ProviderEventTypes.PaymentFailed ? "The provider declined the payment." : null,
            });
            await svc.HandleWebhookAsync(payload, SimulatedPaymentProvider.Sign(secret, payload), ct);
            return ToResult(await svc.GetAsync(account, id, ct), created: false);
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

    private static object Money(long minor) => new { amount = minor / 100m, minor, currency = "USD" };

    private static IResult ToResult(PaymentSessionResult r, bool created) => r.Outcome switch
    {
        PaymentOutcome.Ok => created
            ? Results.Json(new { session = ToDto(r.Session!), hostedUrl = r.HostedUrl }, statusCode: StatusCodes.Status201Created)
            : Results.Ok(ToDto(r.Session!)),
        PaymentOutcome.Invalid => Results.Json(new { code = "VALIDATION_FAILED", message = "Check the highlighted fields.", errors = r.Errors }, statusCode: StatusCodes.Status400BadRequest),
        PaymentOutcome.NotFound => Results.Json(new { code = r.Code, message = r.Message }, statusCode: StatusCodes.Status404NotFound),
        PaymentOutcome.Conflict => Results.Json(new { code = r.Code, message = r.Message }, statusCode: StatusCodes.Status409Conflict),
        _ => Results.Json(new { code = r.Code ?? "REJECTED", message = r.Message ?? "We could not start the payment." }, statusCode: StatusCodes.Status422UnprocessableEntity),
    };

    private static object ToDto(PaymentSessionView s) => new
    {
        id = s.Id, status = s.Status, payMode = s.PayMode, cadence = s.Cadence, autoRenewOptIn = s.AutoRenewOptIn, installmentCount = s.InstallmentCount,
        amountDueNow = Money(s.AmountDueNowMinor), total = Money(s.TotalMinor), orderNumber = s.OrderNumber, customerName = s.CustomerName, email = s.Email,
        bookingSummary = s.BookingSummary.Select(b => new { description = b.Description, serviceDate = b.ServiceDate, text = b.Text }),
        holdReleased = s.HoldReleased, paymentMethodSaved = s.PaymentMethodSaved, receiptSent = s.ReceiptSent, failureReason = s.FailureReason,
        next = s.Next is null ? null : new { label = s.Next.Label, amount = Money(s.Next.AmountMinor) },
        snapshot = s.Snapshot,
    };
}
