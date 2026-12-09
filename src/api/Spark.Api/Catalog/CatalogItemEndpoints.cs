using Spark.Api.Authorization;
using Spark.Api.Endpoints;
using Spark.Application.Authorization;
using Spark.Application.Catalog;
using Spark.Domain.Authorization;
using Spark.Domain.Catalog;

namespace Spark.Api.Catalog;

/// <summary>Catalog items (contract packages): <c>/admin/items[/{id}]</c>, Central Admin only (ChangePackages), deny by default.</summary>
public sealed class CatalogItemEndpoints : IEndpointModule
{
    public sealed record ItemRequest(string? Sku, string? Name, string? Category, string? Unit, string? Description, string? ImageUrl, string? ImageAlt, bool? Active);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/admin/items");
        admin.AddEndpointFilter(AdminGuard);

        admin.MapGet("", async (ICatalogItemService svc, CancellationToken ct) =>
            Results.Ok(new { items = (await svc.ListAsync(ct)).Select(ToDto) }));

        admin.MapGet("/{id:guid}", async (Guid id, ICatalogItemService svc, CancellationToken ct) =>
            await svc.GetAsync(id, ct) is { } item ? Results.Ok(ToDto(item)) : NotFound());

        admin.MapPost("", async (ItemRequest? body, HttpContext http, ICatalogItemService svc, CancellationToken ct) =>
            ToResult(await svc.CreateAsync(Actor(http), ToInput(body), ct), created: true));

        admin.MapPut("/{id:guid}", async (Guid id, ItemRequest? body, HttpContext http, ICatalogItemService svc, CancellationToken ct) =>
            ToResult(await svc.UpdateAsync(Actor(http), id, ToInput(body), ct), created: false));
    }

    private static Guid Actor(HttpContext http) => ((StaffPrincipal)http.Items[StaffAuthorizationExtensions.PrincipalItemKey]!).StaffId;

    private static CatalogItemInput ToInput(ItemRequest? b) =>
        new(b?.Sku, b?.Name, b?.Category, b?.Unit, b?.Description, b?.ImageUrl, b?.ImageAlt, b?.Active);

    private static object ToDto(CatalogItem i) => new
    {
        id = i.Id, sku = i.Sku, name = i.Name, category = i.Category, unit = i.Unit, description = i.Description,
        imageUrl = i.ImageUrl, imageAlt = i.ImageAlt, active = i.Active, version = i.Version,
    };

    private static IResult NotFound() => Results.NotFound(new { code = "NOT_FOUND", message = "Catalog item not found." });

    private static IResult ToResult(CatalogItemResult r, bool created) => r.Outcome switch
    {
        CatalogItemOutcome.Ok => created ? Results.Json(ToDto(r.Item!), statusCode: StatusCodes.Status201Created) : Results.Ok(ToDto(r.Item!)),
        CatalogItemOutcome.NotFound => NotFound(),
        CatalogItemOutcome.SkuExists => Results.Json(new { code = "SKU_EXISTS", message = "An item with this SKU already exists." },
            statusCode: StatusCodes.Status422UnprocessableEntity),
        CatalogItemOutcome.ItemInUse => Results.Json(new
        {
            code = "ITEM_IN_USE",
            message = "This item is used by published packages. Change those packages first.",
            packages = r.Packages!.Select(p => new { id = p.Id, name = p.Name }),
        }, statusCode: StatusCodes.Status409Conflict),
        _ => Results.Json(new { code = "VALIDATION_FAILED", message = "Check the highlighted fields.", errors = r.Errors },
            statusCode: StatusCodes.Status400BadRequest),
    };

    /// <summary>Same US-003 staff authentication and permission model as the locations admin routes.</summary>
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
            log.LogWarning("Admin items denied. Method={Method} Path={Path} StaffId={StaffId}",
                http.Request.Method, http.Request.Path.Value, auth.Principal?.StaffId);
            return Results.Json(new { code = "FORBIDDEN", message = "You do not have permission to do this." }, statusCode: StatusCodes.Status403Forbidden);
        }
        http.Items[StaffAuthorizationExtensions.PrincipalItemKey] = auth.Principal;
        return await next(ctx);
    }
}
