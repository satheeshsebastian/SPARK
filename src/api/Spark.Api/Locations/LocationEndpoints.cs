using Spark.Api.Authorization;
using Spark.Api.Endpoints;
using Spark.Application.Authorization;
using Spark.Application.Locations;
using Spark.Domain.Authorization;
using Spark.Domain.Locations;

namespace Spark.Api.Locations;

/// <summary>
/// Locations and service areas (contract admin v2): <c>/admin/locations</c> (Central Admin only, ManageLocations),
/// <c>/staff/locations[/{locationId}]</c> (scoped by the US-003 staff guard), <c>/locations/service-area</c> (public availability check).
/// </summary>
public sealed class LocationEndpoints : IEndpointModule
{
    public sealed record LocationRequest(string? Name, string? TimeZone, string[]? PostalCodes, int? DefaultCapacity, bool? Active);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/admin/locations");
        admin.AddEndpointFilter(AdminGuard);

        admin.MapGet("", async (ILocationService svc, CancellationToken ct) =>
            Results.Ok(new { items = (await svc.ListAllAsync(ct)).Select(ToDto) }));

        admin.MapPost("", async (LocationRequest? body, ILocationService svc, CancellationToken ct) =>
            ToResult(await svc.CreateAsync(ToInput(body), ct), created: true));

        admin.MapPut("/{id:guid}", async (Guid id, LocationRequest? body, ILocationService svc, CancellationToken ct) =>
            ToResult(await svc.UpdateAsync(id, ToInput(body), ct), created: false));

        // Scoped reads: the staff guard already rejects a locationId outside the caller's assignment with 403.
        app.MapGet("/staff/locations", async (HttpContext http, ILocationService svc, CancellationToken ct) =>
        {
            var p = (StaffPrincipal)http.Items[StaffAuthorizationExtensions.PrincipalItemKey]!;
            return Results.Ok(new { items = (await svc.ListForAsync(p, ct)).Select(ToDto) });
        });

        app.MapGet("/staff/locations/{locationId}", async (string locationId, HttpContext http, ILocationService svc, CancellationToken ct) =>
        {
            var p = (StaffPrincipal)http.Items[StaffAuthorizationExtensions.PrincipalItemKey]!;
            var found = Guid.TryParse(locationId, out var id) ? await svc.GetForAsync(p, id, ct) : null;
            return found is null ? Results.NotFound(new { code = "NOT_FOUND", message = "Location not found." }) : Results.Ok(ToDto(found));
        });

        app.MapGet("/locations/service-area", async (string? postalCode, ILocationService svc, CancellationToken ct) =>
        {
            var r = await svc.CheckServiceAreaAsync(postalCode, ct);
            return Results.Ok(new { serviceable = r.Serviceable, locationId = r.LocationId, locationName = r.LocationName });
        }).AllowAnonymous();
    }

    private static LocationInput ToInput(LocationRequest? b) =>
        new(b?.Name, b?.TimeZone, b?.PostalCodes, b?.DefaultCapacity, b?.Active);

    private static object ToDto(Location l) => new
    {
        id = l.Id, name = l.Name, timeZone = l.TimeZone, postalCodes = l.PostalCodes, defaultCapacity = l.DefaultCapacity, active = l.Active,
    };

    private static IResult ToResult(LocationResult r, bool created) => r.Outcome switch
    {
        LocationOutcome.Ok => created ? Results.Json(ToDto(r.Location!), statusCode: StatusCodes.Status201Created) : Results.Ok(ToDto(r.Location!)),
        LocationOutcome.NotFound => Results.NotFound(new { code = "NOT_FOUND", message = "Location not found." }),
        LocationOutcome.AreaOverlap => Results.Json(new
        {
            code = "AREA_OVERLAP",
            message = $"ZIP {r.OverlapPostalCode} is already served by {r.OverlapLocationName}.",
            postalCode = r.OverlapPostalCode,
            locationName = r.OverlapLocationName,
        }, statusCode: StatusCodes.Status422UnprocessableEntity),
        _ => Results.Json(new { code = "VALIDATION_FAILED", message = "Check the highlighted fields.", errors = r.Errors },
            statusCode: StatusCodes.Status400BadRequest),
    };

    /// <summary>Reuses the US-003 staff authentication and permission model for the non-/staff admin route (deny by default).</summary>
    private static async ValueTask<object?> AdminGuard(EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        var http = ctx.HttpContext;
        var svc = http.RequestServices.GetRequiredService<IStaffRoleService>();
        var log = http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Spark.StaffAuthorization");

        var header = http.Request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            return Results.Json(new { code = "UNAUTHENTICATED", message = "Sign in to continue." }, statusCode: StatusCodes.Status401Unauthorized);

        var auth = await svc.AuthenticateAsync(header["Bearer ".Length..].Trim(), http.RequestAborted);
        if (auth.Outcome == StaffAuthOutcome.Expired)
            return Results.Json(new { code = "UNAUTHENTICATED", message = "Your session has expired. Sign in again." }, statusCode: StatusCodes.Status401Unauthorized);
        if (auth.Outcome != StaffAuthOutcome.Authenticated || auth.Principal is null
            || svc.Authorize(auth.Principal, [StaffPermission.StaffAccess, StaffPermission.ManageLocations], null) != AccessDecision.Allowed)
        {
            log.LogWarning("Admin locations denied. Method={Method} Path={Path} StaffId={StaffId}",
                http.Request.Method, http.Request.Path.Value, auth.Principal?.StaffId);
            return Results.Json(new { code = "FORBIDDEN", message = "You do not have permission to do this." }, statusCode: StatusCodes.Status403Forbidden);
        }
        http.Items[StaffAuthorizationExtensions.PrincipalItemKey] = auth.Principal;
        return await next(ctx);
    }
}
