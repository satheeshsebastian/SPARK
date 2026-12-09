using Spark.Api.Endpoints;
using Spark.Application.Payments;
using Spark.Infrastructure.Payments;

namespace Spark.Api.Payments;

/// <summary>
/// <c>POST /webhooks/payments</c> (contract cart-checkout v2): the provider's signed, idempotent notification. No customer session: the
/// signature over the raw body is the only authentication, and an invalid or missing signature is rejected with 400 before anything is read.
/// It answers 200 for processed, repeated and ignored events so the provider stops retrying.
/// </summary>
public sealed class WebhookEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapPost("/webhooks/payments", async (HttpContext http, IPaymentSessionService svc, CancellationToken ct) =>
        {
            using var reader = new StreamReader(http.Request.Body);
            var raw = await reader.ReadToEndAsync(ct);
            var r = await svc.HandleWebhookAsync(raw, http.Request.Headers[SimulatedPaymentProvider.SignatureHeader].ToString(), ct);
            return r.Outcome switch
            {
                WebhookOutcome.InvalidSignature => Results.Json(new { code = "INVALID_SIGNATURE", message = "The webhook signature is not valid." }, statusCode: StatusCodes.Status400BadRequest),
                WebhookOutcome.Invalid => Results.Json(new { code = "INVALID_EVENT", message = "The event cannot be applied." }, statusCode: StatusCodes.Status422UnprocessableEntity),
                _ => Results.Ok(new { outcome = r.Outcome.ToString().ToUpperInvariant(), status = r.Status }),
            };
        }).AllowAnonymous();
    }
}
