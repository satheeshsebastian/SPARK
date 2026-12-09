using Spark.Api.Endpoints;
using Spark.Application.Customers;
using Spark.Application.Plans;
using Spark.Domain.Plans;

namespace Spark.Api.Plans;

/// <summary>
/// Package configuration of a plan line (contract pricing v2, UC-029): <c>GET/PUT /me/plans/{planId}/lines/{lineId}/configuration</c>.
/// Requires a customer session; another customer's ids are 404. Error codes follow the pricing contract
/// (<c>PART_REQUIRED</c>, <c>ROOMS_BELOW_DEFAULT</c>, <c>ROOMS_ABOVE_MAX</c>, <c>PACKAGE_NOT_AVAILABLE</c>).
/// </summary>
public sealed class PackageSelectionEndpoints : IEndpointModule
{
    public sealed record ConfigureBody(string? Scope, Guid? TierId, int? Rooms, List<Guid>? RoomTypeIds, List<Guid>? AreaIds);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapGet("/me/plans/{planId:guid}/lines/{lineId:guid}/configuration", async (Guid planId, Guid lineId, HttpContext http,
            ICustomerProfileService profiles, IPackageSelectionService svc, CancellationToken ct) =>
        {
            if (await Account(http, profiles, ct) is not { } account) return Unauthenticated();
            return ToResult(await svc.GetAsync(account, planId, lineId, ct));
        });

        app.MapPut("/me/plans/{planId:guid}/lines/{lineId:guid}/configuration", async (Guid planId, Guid lineId, ConfigureBody? body, HttpContext http,
            ICustomerProfileService profiles, IPackageSelectionService svc, CancellationToken ct) =>
        {
            if (await Account(http, profiles, ct) is not { } account) return Unauthenticated();
            var request = body is null ? null : new ConfigureRequest(body.Scope, body.TierId, body.Rooms, body.RoomTypeIds, body.AreaIds);
            return ToResult(await svc.SaveAsync(account, planId, lineId, request, ct));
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

    private static IResult ToResult(ConfigurationResult r) => r.Outcome switch
    {
        ConfigurationOutcome.Ok => Results.Ok(new
        {
            configuration = r.Selection is null ? null : ToDto(r.Selection),
            breakdown = r.Breakdown,
        }),
        ConfigurationOutcome.Invalid => Results.Json(new { code = "VALIDATION_FAILED", message = "Check the highlighted fields.", errors = r.Errors }, statusCode: StatusCodes.Status400BadRequest),
        ConfigurationOutcome.NotFound => Results.Json(new { code = "NOT_FOUND", message = r.Message }, statusCode: StatusCodes.Status404NotFound),
        _ => Results.Json(new { code = r.Code, message = r.Message }, statusCode: StatusCodes.Status422UnprocessableEntity),
    };

    private static object ToDto(PackageSelection s) => new
    {
        planLineId = s.PlanLineId,
        scope = PackageSelection.ScopeName(s.Scope),
        tierId = s.TierId,
        rooms = s.Rooms,
        roomTypeIds = s.RoomTypeIds,
        areaIds = s.AreaIds,
    };
}
