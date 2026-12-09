using Spark.Api.Authorization;
using Spark.Api.Endpoints;
using Spark.Application.Authorization;
using Spark.Application.Packages;
using Spark.Domain.Authorization;
using Spark.Domain.Packages;

namespace Spark.Api.Packages;

/// <summary>Package administration (contract packages): <c>/admin/packages...</c>, Central Admin only (ChangePackages), deny by default.</summary>
public sealed class PackageEndpoints : IEndpointModule
{
    public sealed record PackageRequest(string? Name, string? Collection, int? DefaultRooms, int? MaxRooms, Guid? SeasonWindowId,
        string? Description, string? ImageUrl, string? ImageAlt);
    public sealed record TierContentRequest(Guid? TierId, int? Quantity, string? QualityNote);
    public sealed record ItemRequest(Guid? CatalogItemId, List<TierContentRequest>? PerTier);
    public sealed record ScopeRequest(Guid? RoomTypeId, Guid? AreaId, bool? Optional, long? OptionalPrice, List<ItemRequest>? Items);
    public sealed record PartRequest(List<ScopeRequest>? Scopes);
    public sealed record PriceRequest(string? Part, Guid? TierId, long? BasePrice, long? ExtraRoomPrice, DateTimeOffset? EffectiveFrom);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/admin/packages");
        admin.AddEndpointFilter(AdminGuard);

        admin.MapGet("", async (IPackageService svc, CancellationToken ct) =>
            Results.Ok(new { packages = (await svc.ListAsync(ct)).Select(ToSummary) }));

        admin.MapGet("/{id:guid}", async (Guid id, IPackageService svc, CancellationToken ct) =>
            await svc.GetAsync(id, ct) is { } p ? Results.Ok(ToDetail(p)) : NotFound());

        admin.MapPost("", async (PackageRequest? body, HttpContext http, IPackageService svc, CancellationToken ct) =>
            ToResult(await svc.CreateAsync(Actor(http), ToInput(body), ct), created: true));

        admin.MapPut("/{id:guid}", async (Guid id, PackageRequest? body, HttpContext http, IPackageService svc, CancellationToken ct) =>
            ToResult(await svc.UpdateAsync(Actor(http), id, ToInput(body), ct), created: false));

        admin.MapPut("/{id:guid}/parts/{kind}", async (Guid id, string kind, PartRequest? body, HttpContext http, IPackageService svc, CancellationToken ct) =>
        {
            if (!TryKind(kind, out var k)) return BadKind();
            var scopes = body?.Scopes?.Select(s => new ScopeDraft(
                (k == PackagePartKind.Interior ? s.RoomTypeId : s.AreaId) ?? Guid.Empty, s.Optional ?? false, s.OptionalPrice,
                (s.Items ?? []).Select(i => new ItemDraft(i.CatalogItemId ?? Guid.Empty,
                    (i.PerTier ?? []).Select(t => new TierContentDraft(t.TierId ?? Guid.Empty, t.Quantity ?? 0, t.QualityNote)).ToList())).ToList())).ToList();
            return ToResult(await svc.SavePartAsync(Actor(http), id, k, scopes, ct), created: false);
        });

        admin.MapPut("/{id:guid}/prices", async (Guid id, List<PriceRequest>? body, HttpContext http, IPackageService svc, CancellationToken ct) =>
        {
            var drafts = new List<PriceDraft>();
            foreach (var r in body ?? [])
            {
                if (!TryKind(r.Part, out var k)) return BadKind();
                drafts.Add(new PriceDraft(k, r.TierId ?? Guid.Empty, r.BasePrice ?? 0, r.ExtraRoomPrice, r.EffectiveFrom));
            }
            return ToResult(await svc.SavePricesAsync(Actor(http), id, drafts, ct), created: false);
        });

        admin.MapPost("/{id:guid}/publish", async (Guid id, HttpContext http, IPackageService svc, CancellationToken ct) =>
            ToResult(await svc.PublishAsync(Actor(http), id, ct), created: false));

        admin.MapPost("/{id:guid}/retire", async (Guid id, HttpContext http, IPackageService svc, CancellationToken ct) =>
            ToResult(await svc.RetireAsync(Actor(http), id, ct), created: false));
    }

    private static Guid Actor(HttpContext http) => ((StaffPrincipal)http.Items[StaffAuthorizationExtensions.PrincipalItemKey]!).StaffId;

    private static PackageInput ToInput(PackageRequest? b) =>
        new(b?.Name, b?.Collection, b?.DefaultRooms, b?.MaxRooms, b?.SeasonWindowId, b?.Description, b?.ImageUrl, b?.ImageAlt);

    private static bool TryKind(string? text, out PackagePartKind kind)
    {
        kind = default;
        if (string.Equals(text, "INTERIOR", StringComparison.OrdinalIgnoreCase)) kind = PackagePartKind.Interior;
        else if (string.Equals(text, "EXTERIOR", StringComparison.OrdinalIgnoreCase)) kind = PackagePartKind.Exterior;
        else return false;
        return true;
    }

    private static IResult BadKind() => Results.Json(new
    {
        code = "VALIDATION_FAILED", message = "Check the highlighted fields.",
        errors = new Dictionary<string, string> { ["part"] = "Part must be INTERIOR or EXTERIOR." },
    }, statusCode: StatusCodes.Status400BadRequest);

    private static string StatusText(PackageStatus s) => s.ToString().ToUpperInvariant();

    private static object ToSummary(Package p) => new
    {
        id = p.Id, name = p.Name, collection = p.Collection, seasonWindowId = p.SeasonWindowId, defaultRooms = p.DefaultRooms,
        maxRooms = p.MaxRooms, status = StatusText(p.Status), version = p.Version,
    };

    private static object ToDetail(Package p) => new
    {
        id = p.Id, name = p.Name, collection = p.Collection, defaultRooms = p.DefaultRooms, maxRooms = p.MaxRooms,
        seasonWindowId = p.SeasonWindowId, description = p.Description, imageUrl = p.ImageUrl, imageAlt = p.ImageAlt,
        status = StatusText(p.Status), version = p.Version,
        parts = p.Parts.OrderBy(x => x.Kind).Select(part => new
        {
            kind = part.Kind.ToString().ToUpperInvariant(),
            scopes = part.Scopes.Select(s => new
            {
                roomTypeId = part.Kind == PackagePartKind.Interior ? s.RefId : (Guid?)null,
                areaId = part.Kind == PackagePartKind.Exterior ? s.RefId : (Guid?)null,
                optional = s.Optional, optionalPrice = s.OptionalPrice,
                items = s.Items.GroupBy(i => i.CatalogItemId).Select(g => new
                {
                    catalogItemId = g.Key,
                    perTier = g.Select(i => new { tierId = i.TierId, quantity = i.Quantity, qualityNote = i.QualityNote }),
                }),
            }),
        }),
        prices = p.Prices.OrderBy(x => x.Part).ThenBy(x => x.TierId).ThenBy(x => x.Version).Select(x => new
        {
            part = x.Part.ToString().ToUpperInvariant(), tierId = x.TierId, basePrice = x.BasePrice, extraRoomPrice = x.ExtraRoomPrice,
            effectiveFrom = x.EffectiveFrom, version = x.Version,
        }),
    };

    private static IResult NotFound() => Results.NotFound(new { code = "NOT_FOUND", message = "Package not found." });

    private static IResult ToResult(PackageResult r, bool created) => r.Outcome switch
    {
        PackageOutcome.Ok => created ? Results.Json(ToDetail(r.Package!), statusCode: StatusCodes.Status201Created) : Results.Ok(ToDetail(r.Package!)),
        PackageOutcome.NotFound => NotFound(),
        PackageOutcome.InvalidState => Results.Json(new { code = "INVALID_STATE", message = "The package status does not allow this action." },
            statusCode: StatusCodes.Status409Conflict),
        PackageOutcome.Incomplete => Results.Json(new { code = "PACKAGE_INCOMPLETE", message = "The package is not complete.", missing = r.Missing },
            statusCode: StatusCodes.Status422UnprocessableEntity),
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
            log.LogWarning("Admin packages denied. Method={Method} Path={Path} StaffId={StaffId}",
                http.Request.Method, http.Request.Path.Value, auth.Principal?.StaffId);
            return Results.Json(new { code = "FORBIDDEN", message = "You do not have permission to do this." }, statusCode: StatusCodes.Status403Forbidden);
        }
        http.Items[StaffAuthorizationExtensions.PrincipalItemKey] = auth.Principal;
        return await next(ctx);
    }
}
