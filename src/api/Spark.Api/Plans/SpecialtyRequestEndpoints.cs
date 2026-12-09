using Spark.Api.Endpoints;
using Spark.Application.Customers;
using Spark.Application.Plans;
using Spark.Domain.Plans;

namespace Spark.Api.Plans;

/// <summary>
/// Specialty requests (contract pricing): <c>POST /me/specialty-requests</c> flags the line CUSTOM_QUOTE;
/// <c>GET /me/plans/{planId}/specialty-requests</c> lists requests plus the unconfirmed costs excluded from the payable total.
/// Requires a customer session; another customer's lines are 404.
/// </summary>
public sealed class SpecialtyRequestEndpoints : IEndpointModule
{
    public sealed record SubmitRequest(Guid? PlanLineId, string? RequestType, string? Description, bool? Acknowledged);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapPost("/me/specialty-requests", async (SubmitRequest? body, HttpContext http, ICustomerProfileService profiles, ISpecialtyRequestService svc, CancellationToken ct) =>
        {
            if (await Account(http, profiles, ct) is not { } account) return Unauthenticated();
            var r = await svc.SubmitAsync(account, body?.PlanLineId, body?.RequestType, body?.Description, body?.Acknowledged == true, ct);
            return r.Outcome switch
            {
                SpecialtyOutcome.Ok => Results.Json(ToDto(r.Request!), statusCode: StatusCodes.Status201Created),
                SpecialtyOutcome.NotFound => Results.Json(new { code = "NOT_FOUND", message = "We could not find that plan line." }, statusCode: StatusCodes.Status404NotFound),
                _ => Results.Json(new { code = "VALIDATION_FAILED", message = "Check the highlighted fields.", errors = r.Errors }, statusCode: StatusCodes.Status400BadRequest),
            };
        });

        app.MapGet("/me/plans/{planId:guid}/specialty-requests", async (Guid planId, HttpContext http, ICustomerProfileService profiles, ISpecialtyRequestService svc, CancellationToken ct) =>
        {
            if (await Account(http, profiles, ct) is not { } account) return Unauthenticated();
            var requests = (await svc.ListAsync(account, planId, ct)).Select(ToDto);
            var unconfirmed = (await svc.UnconfirmedAsync(account, planId, ct))
                .Select(u => new { lineId = u.LineId, label = u.Label, reason = u.Reason });
            return Results.Ok(new { planId, requests, unconfirmed });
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

    private static object ToDto(SpecialtyRequest r) => new
    {
        id = r.Id, planId = r.PlanId, planLineId = r.PlanLineId, requestType = r.RequestType, description = r.Description,
        status = r.Status, flag = SpecialtyRequest.CustomQuoteStatus, acknowledged = r.Acknowledged,
    };
}
