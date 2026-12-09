using Spark.Api.Endpoints;
using Spark.Application.Assistant;
using Spark.Application.Customers;

namespace Spark.Api.Assistant;

/// <summary>
/// The chat assistant (contract assistant v2, UC-015). Signed-in customers only.
/// <c>POST /assistant/sessions</c> opens a conversation; <c>POST /assistant/sessions/{id}/messages</c> answers one message with the reply, an
/// optional priced <c>suggestion</c> and, only when the customer directed a cart change, <c>cartChanged</c> with the cart line id and the normal
/// checkout path. Prices are minor units from the shared pricing engine; money is <c>{ amount, minor, currency }</c>.
/// </summary>
public sealed class AssistantChatEndpoints : IEndpointModule
{
    public sealed record MessageBody(string? Text);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapPost("/assistant/sessions", async (HttpContext http, ICustomerProfileService profiles, IAssistantChatService svc, CancellationToken ct) =>
            await Account(http, profiles, ct) is not { } account ? Unauthenticated()
                : ToResult(await svc.StartAsync(account, ct), StatusCodes.Status201Created));

        app.MapPost("/assistant/sessions/{id:guid}/messages", async (Guid id, MessageBody? body, HttpContext http, ICustomerProfileService profiles, IAssistantChatService svc, CancellationToken ct) =>
            await Account(http, profiles, ct) is not { } account ? Unauthenticated()
                : ToResult(await svc.SendAsync(account, id, body?.Text, ct), StatusCodes.Status200OK));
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

    private static object Money(long minor) => new { amount = minor / 100m, minor, currency = "USD" };

    private static IResult ToResult(AssistantResult r, int okStatus) => r.Outcome switch
    {
        AssistantOutcome.Ok when r.Reply is { } reply => Results.Json(new
        {
            sessionId = r.SessionId,
            messageId = reply.MessageId,
            text = reply.Text,
            suggestion = reply.Suggestion is { } s ? ToDto(s) : null,
            cartChanged = reply.CartChanged,
            lineId = reply.LineId,
            checkoutPath = reply.CheckoutPath,
        }, statusCode: okStatus),
        AssistantOutcome.Ok => Results.Json(new { sessionId = r.SessionId, greeting = r.Greeting }, statusCode: okStatus),
        AssistantOutcome.NotFound => Results.Json(new { code = r.Code ?? "NOT_FOUND", message = r.Message ?? "Not found." }, statusCode: StatusCodes.Status404NotFound),
        AssistantOutcome.Invalid => Results.Json(new { code = "VALIDATION_FAILED", message = "Check the highlighted fields.", errors = r.Errors }, statusCode: StatusCodes.Status400BadRequest),
        _ => Results.Json(new { code = r.Code ?? "ASSISTANT_UNAVAILABLE", message = r.Message ?? "The assistant is unavailable right now." }, statusCode: StatusCodes.Status503ServiceUnavailable),
    };

    private static object ToDto(AssistantSuggestion s) => new
    {
        packageId = s.PackageId, packageName = s.PackageName, collection = s.Collection, scope = s.Scope, tierId = s.TierId, tier = s.Tier,
        rooms = s.Rooms, roomTypeIds = s.RoomTypeIds, addOns = s.AddOns.Select(a => new { addOnId = a.AddOnId, name = a.Name, qty = a.Qty }),
        price = Money(s.PriceMinor), includes = s.Includes,
    };
}
