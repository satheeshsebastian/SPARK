using Spark.Api.Endpoints;
using Spark.Application.Authorization;
using Spark.Domain.Authorization;

namespace Spark.Api.Authorization;

/// <summary>Explicit permission requirement for a staff endpoint (added on top of the route rules): <c>.RequireStaffPermission(p)</c>.</summary>
public sealed record StaffPermissionMetadata(StaffPermission Permission);

public static class StaffAuthorizationExtensions
{
    public const string PrincipalItemKey = "spark.staff.principal";

    public static TBuilder RequireStaffPermission<TBuilder>(this TBuilder builder, StaffPermission permission)
        where TBuilder : IEndpointConventionBuilder => builder.WithMetadata(new StaffPermissionMetadata(permission));

    /// <summary>
    /// Deny-by-default guard for every endpoint under <c>/api/v1/staff</c> (except <c>/staff/auth/*</c>): staff token required (401 if none,
    /// 403 for a customer or any non-staff token), then role and location checks (403, denial logged without PII).
    /// Applied once to the /api/v1 group, so every later story's staff endpoints are covered without opting in.
    /// </summary>
    public static void ApplyStaffGuard(this IEndpointRouteBuilder group)
    {
        if (group is not IEndpointConventionBuilder builder)
            throw new InvalidOperationException("The staff guard must be applied to a route group.");
        builder.AddEndpointFilter(Guard);
    }

    private static async ValueTask<object?> Guard(EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        var http = ctx.HttpContext;
        var path = http.Request.Path.Value ?? "";
        if (!StaffRouteRules.IsStaffPath(path) || StaffRouteRules.IsStaffAuthPath(path)) return await next(ctx);

        var svc = http.RequestServices.GetRequiredService<IStaffRoleService>();
        var log = http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Spark.StaffAuthorization");

        var header = http.Request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            return Results.Json(Body("UNAUTHENTICATED", "Sign in to continue."), statusCode: StatusCodes.Status401Unauthorized);

        var auth = await svc.AuthenticateAsync(header["Bearer ".Length..].Trim(), http.RequestAborted);
        if (auth.Outcome == StaffAuthOutcome.Expired)
            return Results.Json(Body("UNAUTHENTICATED", "Your session has expired. Sign in again."), statusCode: StatusCodes.Status401Unauthorized);
        if (auth.Outcome != StaffAuthOutcome.Authenticated || auth.Principal is null)
        {
            log.LogWarning("Staff endpoint denied: non-staff credential. Method={Method} Path={Path}", http.Request.Method, path);
            return Forbidden();
        }

        var principal = auth.Principal;
        var required = StaffRouteRules.Resolve(http.Request.Method, path).ToHashSet();
        var meta = http.GetEndpoint()?.Metadata.GetOrderedMetadata<StaffPermissionMetadata>();
        if (meta is not null) foreach (var m in meta) required.Add(m.Permission);

        var location = http.Request.RouteValues["locationId"]?.ToString();
        if (location is null && http.Request.Query.TryGetValue("locationId", out var q)) location = q.ToString();

        var decision = svc.Authorize(principal, required, location);
        if (decision != AccessDecision.Allowed)
        {
            log.LogWarning(
                "Staff action denied: {Decision}. StaffId={StaffId} Role={Role} Method={Method} Path={Path} Required={Required} LocationId={LocationId}",
                decision, principal.StaffId, StaffPolicy.ToCode(principal.Role), http.Request.Method, path,
                string.Join(',', required.Where(p => p != StaffPermission.StaffAccess)), location);
            return Forbidden();
        }

        http.Items[PrincipalItemKey] = principal;
        return await next(ctx);
    }

    private static IResult Forbidden() =>
        Results.Json(Body("FORBIDDEN", "You do not have permission to do this."), statusCode: StatusCodes.Status403Forbidden);

    private static object Body(string code, string message) => new { code, message };
}

/// <summary>Staff realm endpoints (contract identity v1): POST /staff/auth/signin, GET /staff/me, GET /staff/roles.</summary>
public sealed class StaffRoleEndpoints : IEndpointModule
{
    public const string GenericSignInMessage = "Sign-in failed. Check your email and password.";

    public sealed record StaffSignInRequest(string? Email, string? Password);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.ApplyStaffGuard();

        app.MapPost("/staff/auth/signin", async (StaffSignInRequest? body, IStaffRoleService svc, CancellationToken ct) =>
        {
            var r = body is null ? new StaffSignInResult(StaffSignInOutcome.InvalidCredentials) : await svc.SignInAsync(body.Email, body.Password, ct);
            if (r.Outcome != StaffSignInOutcome.Success)
                return Results.Json(new { code = "INVALID_CREDENTIALS", message = GenericSignInMessage }, statusCode: StatusCodes.Status401Unauthorized);
            return Results.Ok(new
            {
                accessToken = r.AccessToken,
                expiresAt = r.ExpiresAt,
                roles = new[] { StaffPolicy.ToCode(r.Principal!.Role) },
                locationIds = r.Principal.LocationIds,
            });
        }).AllowAnonymous();

        app.MapGet("/staff/me", (HttpContext http) =>
        {
            var p = (StaffPrincipal)http.Items[StaffAuthorizationExtensions.PrincipalItemKey]!;
            return Results.Ok(new { staffId = p.StaffId, roles = new[] { StaffPolicy.ToCode(p.Role) }, locationIds = p.LocationIds });
        });

        app.MapGet("/staff/roles", (IStaffRoleService svc) =>
        {
            var rows = svc.PermissionMatrix().Select(row => new
            {
                permission = row.Label,
                crewManager = row.Permissions.All(p => StaffPolicy.Allows(StaffRole.LocationCrewManager, p)),
                locationAdmin = row.Permissions.All(p => StaffPolicy.Allows(StaffRole.LocationAdmin, p)),
                centralAdmin = row.Permissions.All(p => StaffPolicy.Allows(StaffRole.CentralAdmin, p)),
            });
            return Results.Ok(new { rows });
        }).RequireStaffPermission(StaffPermission.ManageRoles);
    }
}
