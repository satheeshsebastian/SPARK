using Spark.Api.Authorization;
using Spark.Api.Endpoints;
using Spark.Application.AdminCatalog;
using Spark.Application.Authorization;
using Spark.Domain.AdminCatalog;
using Spark.Domain.Authorization;

namespace Spark.Api.AdminCatalog;

/// <summary>
/// Seasons: <c>/admin/seasons[/{id}]</c>, Central Admin only (ChangePackages), deny by default; plus the public
/// read-only storefront view <c>GET /seasons</c> that reflects the booking windows (AC-027).
/// </summary>
public sealed class SeasonEndpoints : IEndpointModule
{
    public sealed record SeasonRequest(string? Collection, int? Year, DateOnly? BookingOpens, DateOnly? BookingCloses, DateOnly? ServiceStart, DateOnly? ServiceEnd);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/admin/seasons");
        admin.AddEndpointFilter(AdminGuard);

        admin.MapGet("", async (ISeasonService svc, CancellationToken ct) =>
            Results.Ok(new { seasons = (await svc.ListAsync(ct)).Select(ToDto) }));

        admin.MapPost("", async (SeasonRequest? body, ISeasonService svc, CancellationToken ct) =>
            ToResult(await svc.CreateAsync(ToInput(body), ct), created: true));

        admin.MapPut("/{id:guid}", async (Guid id, SeasonRequest? body, ISeasonService svc, CancellationToken ct) =>
            ToResult(await svc.UpdateAsync(id, ToInput(body), ct), created: false));

        app.MapGet("/seasons", async (ISeasonService svc, CancellationToken ct) =>
            Results.Ok(new
            {
                seasons = (await svc.StorefrontAsync(ct)).Select(v => new
                {
                    collection = v.Season.Collection, year = v.Season.Year,
                    bookingOpens = v.Season.BookingOpens, bookingCloses = v.Season.BookingCloses,
                    serviceStart = v.Season.ServiceStart, serviceEnd = v.Season.ServiceEnd,
                    availability = v.Availability.ToString().ToLowerInvariant(),
                    selectable = v.Availability == SeasonAvailability.Open,
                }),
            }));
    }

    private static SeasonInput ToInput(SeasonRequest? b) =>
        new(b?.Collection, b?.Year, b?.BookingOpens, b?.BookingCloses, b?.ServiceStart, b?.ServiceEnd);

    private static object ToDto(Season s) => new
    {
        id = s.Id, collection = s.Collection, year = s.Year, bookingOpens = s.BookingOpens, bookingCloses = s.BookingCloses,
        serviceStart = s.ServiceStart, serviceEnd = s.ServiceEnd,
    };

    private static IResult ToResult(SeasonResult r, bool created) => r.Outcome switch
    {
        SeasonOutcome.Ok => created ? Results.Json(ToDto(r.Season!), statusCode: StatusCodes.Status201Created) : Results.Ok(ToDto(r.Season!)),
        SeasonOutcome.NotFound => Results.NotFound(new { code = "NOT_FOUND", message = "Season not found." }),
        SeasonOutcome.Duplicate => Results.Json(new { code = "SEASON_EXISTS", message = "This season already exists for that year." },
            statusCode: StatusCodes.Status409Conflict),
        _ => Results.Json(new { code = "VALIDATION_FAILED", message = "Check the highlighted fields.", errors = r.Errors },
            statusCode: StatusCodes.Status400BadRequest),
    };

    /// <summary>Same US-003 staff authentication and permission model as the other admin routes.</summary>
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
            || svc.Authorize(auth.Principal, [StaffPermission.StaffAccess, StaffPermission.ChangePackages], null) != AccessDecision.Allowed)
        {
            log.LogWarning("Admin seasons denied. Method={Method} Path={Path} StaffId={StaffId}",
                http.Request.Method, http.Request.Path.Value, auth.Principal?.StaffId);
            return Results.Json(new { code = "FORBIDDEN", message = "You do not have permission to do this." }, statusCode: StatusCodes.Status403Forbidden);
        }
        http.Items[StaffAuthorizationExtensions.PrincipalItemKey] = auth.Principal;
        return await next(ctx);
    }
}
