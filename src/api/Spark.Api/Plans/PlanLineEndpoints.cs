using Spark.Api.Endpoints;
using Spark.Application.Customers;
using Spark.Application.Plans;
using Spark.Domain.Plans;

namespace Spark.Api.Plans;

/// <summary>
/// Customer plan lines (contract catalog v1): <c>GET/POST /me/plans/{id}/lines</c>, <c>PUT/DELETE /me/plans/{id}/lines/{lineId}</c>.
/// Requires a customer session; lines are always scoped to the authenticated account (another customer's ids are 404).
/// </summary>
public sealed class PlanLineEndpoints : IEndpointModule
{
    public sealed record AddRequest(Guid? HomeId, List<SelectionRequest>? Selections);
    public sealed record SelectionRequest(string? Season, int? Year, Guid? PackageId);
    public sealed record ChangeRequest(Guid? PackageId);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapGet("/me/plans/{planId:guid}/lines", async (Guid planId, HttpContext http, ICustomerProfileService profiles, IPlanLineService svc, CancellationToken ct) =>
        {
            if (await Account(http, profiles, ct) is not { } account) return Unauthenticated();
            return Results.Ok(new { planId, lines = (await svc.ListAsync(account, planId, ct)).Select(ToDto) });
        });

        app.MapPost("/me/plans/{planId:guid}/lines", async (Guid planId, AddRequest? body, HttpContext http, ICustomerProfileService profiles, IPlanLineService svc, CancellationToken ct) =>
        {
            if (await Account(http, profiles, ct) is not { } account) return Unauthenticated();
            var selections = body?.Selections?.Select(s => new PlanLineSelection(s.Season, s.Year, s.PackageId)).ToList();
            return ToResult(await svc.AddAsync(account, planId, body?.HomeId, selections, ct), planId, created: true);
        });

        app.MapPut("/me/plans/{planId:guid}/lines/{lineId:guid}", async (Guid planId, Guid lineId, ChangeRequest? body, HttpContext http, ICustomerProfileService profiles, IPlanLineService svc, CancellationToken ct) =>
        {
            if (await Account(http, profiles, ct) is not { } account) return Unauthenticated();
            return ToResult(await svc.ChangePackageAsync(account, planId, lineId, body?.PackageId, ct), planId, created: false);
        });

        app.MapDelete("/me/plans/{planId:guid}/lines/{lineId:guid}", async (Guid planId, Guid lineId, HttpContext http, ICustomerProfileService profiles, IPlanLineService svc, CancellationToken ct) =>
        {
            if (await Account(http, profiles, ct) is not { } account) return Unauthenticated();
            return await svc.RemoveAsync(account, planId, lineId, ct)
                ? Results.NoContent()
                : Results.Json(new { code = "NOT_FOUND", message = "We could not find that plan line." }, statusCode: StatusCodes.Status404NotFound);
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

    private static IResult ToResult(PlanLineResult r, Guid planId, bool created) => r.Outcome switch
    {
        PlanLineOutcome.Ok when created => Results.Json(new { planId, lines = r.Lines!.Select(ToDto) }, statusCode: StatusCodes.Status201Created),
        PlanLineOutcome.Ok => Results.Ok(ToDto(r.Lines![0])),
        PlanLineOutcome.Invalid => Results.Json(new { code = "VALIDATION_FAILED", message = "Check the highlighted fields.", errors = r.Errors }, statusCode: StatusCodes.Status400BadRequest),
        PlanLineOutcome.NotFound => Results.Json(new { code = "NOT_FOUND", message = r.Message }, statusCode: StatusCodes.Status404NotFound),
        PlanLineOutcome.Duplicate => Results.Json(new { code = r.Code, message = r.Message, index = r.Index }, statusCode: StatusCodes.Status409Conflict),
        _ => Results.Json(new { code = r.Code, message = r.Message, reason = r.Message, index = r.Index }, statusCode: StatusCodes.Status422UnprocessableEntity),
    };

    private static object ToDto(PlanLine l) => new
    {
        id = l.Id, planId = l.PlanId, homeId = l.HomeId, season = l.Season, year = l.Year, packageId = l.PackageId, packageName = l.PackageName,
    };
}
