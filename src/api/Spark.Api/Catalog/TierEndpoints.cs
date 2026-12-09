using Spark.Api.Authorization;
using Spark.Api.Endpoints;
using Spark.Application.Authorization;
using Spark.Application.Catalog;
using Spark.Domain.Authorization;
using Spark.Domain.Catalog;

namespace Spark.Api.Catalog;

/// <summary>
/// Tiers, room types, exterior areas and add-ons (contract packages): <c>/admin/tiers</c>, <c>/admin/room-types</c>,
/// <c>/admin/exterior-areas</c>, <c>/admin/addons</c>. Central Admin only (ChangePackages), deny by default.
/// </summary>
public sealed class TierEndpoints : IEndpointModule
{
    public sealed record TierRequest(string? Code, string? Name, string? Description, string? QualityRules);
    public sealed record RoomTypeRequest(string? Name, bool? Active);
    public sealed record AddOnRequest(Guid? CatalogItemId, long? Price, int? MaxQuantity, Guid[]? PackageIds, bool? Active);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var tiers = app.MapGroup("/admin/tiers");
        tiers.AddEndpointFilter(AdminGuard);
        tiers.MapGet("", async (HttpContext http, ITierService svc, CancellationToken ct) =>
            Results.Ok(new { tiers = (await svc.ListTiersAsync(Actor(http), ct)).Select(ToDto) }));
        tiers.MapPost("", async (TierRequest? b, HttpContext http, ITierService svc, CancellationToken ct) =>
            ToResult(await svc.CreateTierAsync(Actor(http), new TierInput(b?.Name, b?.Description, b?.QualityRules, b?.Code), ct), ToDto, "TIER_EXISTS", "This tier already exists.", true));
        tiers.MapPut("/{id:guid}", async (Guid id, TierRequest? b, HttpContext http, ITierService svc, CancellationToken ct) =>
            ToResult(await svc.UpdateTierAsync(Actor(http), id, new TierInput(b?.Name, b?.Description, b?.QualityRules), ct), ToDto, "TIER_EXISTS", "This tier already exists.", false));

        MapRoomTypes(app, "/admin/room-types", AreaKind.Interior, "Room type");
        MapRoomTypes(app, "/admin/exterior-areas", AreaKind.Exterior, "Exterior area");

        var addons = app.MapGroup("/admin/addons");
        addons.AddEndpointFilter(AdminGuard);
        addons.MapGet("", async (ITierService svc, CancellationToken ct) =>
            Results.Ok(new { addOns = (await svc.ListAddOnsAsync(ct)).Select(ToDto) }));
        addons.MapGet("/{id:guid}", async (Guid id, ITierService svc, CancellationToken ct) =>
            await svc.GetAddOnAsync(id, ct) is { } a ? Results.Ok(ToDto(a)) : NotFound());
        addons.MapPost("", async (AddOnRequest? b, HttpContext http, ITierService svc, CancellationToken ct) =>
            ToResult(await svc.CreateAddOnAsync(Actor(http), ToInput(b), ct), ToDto, "ADDON_EXISTS", "An add-on for this catalog item already exists.", true));
        addons.MapPut("/{id:guid}", async (Guid id, AddOnRequest? b, HttpContext http, ITierService svc, CancellationToken ct) =>
            ToResult(await svc.UpdateAddOnAsync(Actor(http), id, ToInput(b), ct), ToDto, "ADDON_EXISTS", "An add-on for this catalog item already exists.", false));
    }

    private static void MapRoomTypes(IEndpointRouteBuilder app, string path, AreaKind kind, string label)
    {
        var g = app.MapGroup(path);
        g.AddEndpointFilter(AdminGuard);
        var key = kind == AreaKind.Interior ? "roomTypes" : "exteriorAreas";
        g.MapGet("", async (ITierService svc, CancellationToken ct) =>
            Results.Json(new Dictionary<string, object> { [key] = (await svc.ListRoomTypesAsync(kind, ct)).Select(ToDto).ToList() }));
        g.MapPost("", async (RoomTypeRequest? b, HttpContext http, ITierService svc, CancellationToken ct) =>
            ToResult(await svc.CreateRoomTypeAsync(Actor(http), kind, new RoomTypeInput(b?.Name, b?.Active), ct), ToDto, "NAME_EXISTS", $"{label} with this name already exists.", true,
                "ROOM_TYPE_IN_USE", $"{label} is used by published packages. Change those packages first."));
        g.MapPut("/{id:guid}", async (Guid id, RoomTypeRequest? b, HttpContext http, ITierService svc, CancellationToken ct) =>
            ToResult(await svc.UpdateRoomTypeAsync(Actor(http), kind, id, new RoomTypeInput(b?.Name, b?.Active), ct), ToDto, "NAME_EXISTS", $"{label} with this name already exists.", false,
                "ROOM_TYPE_IN_USE", $"{label} is used by published packages. Change those packages first."));
    }

    private static Guid Actor(HttpContext http) => ((StaffPrincipal)http.Items[StaffAuthorizationExtensions.PrincipalItemKey]!).StaffId;

    private static AddOnInput ToInput(AddOnRequest? b) => new(b?.CatalogItemId, b?.Price, b?.MaxQuantity, b?.PackageIds, b?.Active);

    private static object ToDto(Tier t) => new
    {
        id = t.Id, code = t.Code, name = t.Name, description = t.Description, qualityRules = t.QualityRules, version = t.Version,
    };

    private static object ToDto(RoomType r) => new { id = r.Id, name = r.Name, active = r.Active, version = r.Version };

    /// <summary><c>price</c> is in minor currency units (cents).</summary>
    private static object ToDto(AddOn a) => new
    {
        id = a.Id, catalogItemId = a.CatalogItemId, price = a.Price, maxQuantity = a.MaxQuantity, packageIds = a.PackageIds,
        active = a.Active, version = a.Version,
    };

    private static IResult NotFound() => Results.NotFound(new { code = "NOT_FOUND", message = "Not found." });

    private static IResult ToResult<T>(ConfigResult<T> r, Func<T, object> dto, string duplicateCode, string duplicateMessage, bool created,
        string inUseCode = "IN_USE", string inUseMessage = "This is used by published packages.") where T : class => r.Outcome switch
    {
        ConfigOutcome.Ok => created ? Results.Json(dto(r.Value!), statusCode: StatusCodes.Status201Created) : Results.Ok(dto(r.Value!)),
        ConfigOutcome.NotFound => NotFound(),
        ConfigOutcome.Duplicate => Results.Json(new { code = duplicateCode, message = duplicateMessage }, statusCode: StatusCodes.Status422UnprocessableEntity),
        ConfigOutcome.InUse => Results.Json(new
        {
            code = inUseCode,
            message = inUseMessage,
            packages = r.Packages!.Select(p => new { id = p.Id, name = p.Name }),
        }, statusCode: StatusCodes.Status409Conflict),
        _ => Results.Json(new { code = "VALIDATION_FAILED", message = "Check the highlighted fields.", errors = r.Errors },
            statusCode: StatusCodes.Status400BadRequest),
    };

    /// <summary>Same US-003 staff authentication and permission model as the catalog item admin routes.</summary>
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
            log.LogWarning("Tier configuration denied. Method={Method} Path={Path} StaffId={StaffId}",
                http.Request.Method, http.Request.Path.Value, auth.Principal?.StaffId);
            return Results.Json(new { code = "FORBIDDEN", message = "You do not have permission to do this." }, statusCode: StatusCodes.Status403Forbidden);
        }
        http.Items[StaffAuthorizationExtensions.PrincipalItemKey] = auth.Principal;
        return await next(ctx);
    }
}
