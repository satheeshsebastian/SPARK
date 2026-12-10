using Spark.Api.Authorization;
using Spark.Api.Endpoints;
using Spark.Application.Assistant;
using Spark.Application.Authorization;
using Spark.Application.Customers;
using Spark.Domain.Authorization;

namespace Spark.Api.Assistant;

/// <summary>
/// Assistant guardrail endpoints (contract assistant v2, UC-015, UC-016). Customers (own sessions only):
/// <c>GET /assistant/sessions/{id}/cart</c> is the current selection with the link to the normal checkout (AC-083),
/// <c>GET /assistant/handoff</c> previews a hand-off and <c>POST /assistant/sessions/{id}/handoff</c> (or <c>POST /assistant/handoff</c> for the latest session)
/// queues it for the customer's location (AC-085). Staff: <c>GET /staff/assistant-handoffs</c> is the location-scoped queue (the US-003 guard enforces roles and locations).
/// </summary>
public sealed class AssistantGuardEndpoints : IEndpointModule
{
    public sealed record HandoffBody(Guid? SessionId, string? Note);

    public sealed record NoteBody(string? Note);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapGet("/assistant/sessions/{id:guid}/cart", async (Guid id, HttpContext http, ICustomerProfileService profiles, IAssistantGuardService svc, CancellationToken ct) =>
        {
            if (await Account(http, profiles, ct) is not { } account) return Unauthenticated();
            var r = await svc.CartSummaryAsync(account, id, ct);
            return r.Outcome != GuardOutcome.Ok ? Failure(r) : Results.Json(new
            {
                suggestion = r.Value!.Suggestion is { } s ? ToDto(s) : null, inCart = r.Value.InCart, lineId = r.Value.LineId,
                checkoutPath = r.Value.CheckoutPath, orderPlaced = false,
            });
        });

        app.MapGet("/assistant/handoff", async (Guid? sessionId, HttpContext http, ICustomerProfileService profiles, IAssistantGuardService svc, CancellationToken ct) =>
        {
            if (await Account(http, profiles, ct) is not { } account) return Unauthenticated();
            var r = await svc.PreviewHandoffAsync(account, sessionId, ct);
            return r.Outcome == GuardOutcome.Ok ? Results.Ok(ToDto(r.Value!)) : Failure(r);
        });

        app.MapPost("/assistant/sessions/{id:guid}/handoff", async (Guid id, NoteBody? body, HttpContext http, ICustomerProfileService profiles, IAssistantGuardService svc, CancellationToken ct) =>
        {
            if (await Account(http, profiles, ct) is not { } account) return Unauthenticated();
            var r = await svc.HandoffAsync(account, id, body?.Note, ct);
            return r.Outcome == GuardOutcome.Ok ? Results.Json(ToDto(r.Value!), statusCode: StatusCodes.Status201Created) : Failure(r);
        });

        app.MapPost("/assistant/handoff", async (HandoffBody? body, HttpContext http, ICustomerProfileService profiles, IAssistantGuardService svc, CancellationToken ct) =>
        {
            if (await Account(http, profiles, ct) is not { } account) return Unauthenticated();
            var r = await svc.HandoffAsync(account, body?.SessionId, body?.Note, ct);
            return r.Outcome == GuardOutcome.Ok ? Results.Json(ToDto(r.Value!), statusCode: StatusCodes.Status201Created) : Failure(r);
        });

        app.MapGet("/staff/assistant-handoffs", async (Guid? locationId, HttpContext http, IAssistantGuardService svc, CancellationToken ct) =>
        {
            var r = await svc.ListQueueAsync((StaffPrincipal)http.Items[StaffAuthorizationExtensions.PrincipalItemKey]!, locationId, ct);
            return r.Outcome != GuardOutcome.Ok ? Failure(r) : Results.Ok(new
            {
                scope = r.Value!.Scope, locationScoped = r.Value.LocationScoped,
                items = r.Value.Items.Select(i => new
                {
                    id = i.Id, reference = i.Reference, customer = i.Customer, reason = i.Reason, reasonLabel = i.ReasonLabel, summary = i.Summary,
                    locationName = i.LocationName, createdUtc = i.CreatedUtc,
                }),
            });
        }).RequireStaffPermission(StaffPermission.ViewBookings);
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

    private static IResult Failure<T>(GuardResult<T> r) => r.Outcome == GuardOutcome.Invalid
        ? Results.Json(new { code = "VALIDATION_FAILED", message = "Check the highlighted fields.", errors = r.Errors }, statusCode: StatusCodes.Status400BadRequest)
        : Results.Json(new { code = "NOT_FOUND", message = r.Message ?? "Not found." }, statusCode: StatusCodes.Status404NotFound);

    private static object Money(long minor) => new { amount = minor / 100m, minor, currency = "USD" };

    private static object ToDto(HandoffView v) => new
    {
        reference = v.Reference, reason = v.Reason, reasonLabel = v.ReasonLabel, summary = v.Summary, locationName = v.LocationName, email = v.Email,
        sent = v.Sent, message = v.Message,
    };

    private static object ToDto(AssistantSuggestion s) => new
    {
        packageId = s.PackageId, packageName = s.PackageName, collection = s.Collection, scope = s.Scope, tierId = s.TierId, tier = s.Tier,
        rooms = s.Rooms, roomTypeIds = s.RoomTypeIds, addOns = s.AddOns.Select(a => new { addOnId = a.AddOnId, name = a.Name, qty = a.Qty }),
        price = Money(s.PriceMinor), includes = s.Includes,
    };
}
