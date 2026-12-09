using Spark.Api.Endpoints;
using Spark.Application.Catalog;
using Spark.Domain.Catalog;

namespace Spark.Api.Catalog;

/// <summary>
/// Public, anonymous, read-only package catalog (contract catalog v1): <c>GET /catalog/packages</c> and <c>GET /catalog/packages/{id}</c>.
/// Only published packages inside an open booking window are exposed; everything else is 404 PACKAGE_NOT_AVAILABLE.
/// </summary>
public sealed class PackageCatalogEndpoints : IEndpointModule
{
    private const int MaxFilterLength = 100;

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapGet("/catalog/packages", async (string? collection, string? season, string? roomType, string? exteriorArea, string? style, string? scope,
            IPackageCatalogService svc, CancellationToken ct) =>
        {
            var errors = new Dictionary<string, string>();
            foreach (var (name, value) in new[] { ("collection", collection), ("season", season), ("roomType", roomType), ("exteriorArea", exteriorArea), ("style", style) })
                if (value is { Length: > MaxFilterLength }) errors[name] = $"Must be at most {MaxFilterLength} characters.";
            var parsed = CatalogScope.Both;
            if (!string.IsNullOrWhiteSpace(scope) && !Enum.TryParse(scope.Trim(), true, out parsed)) errors["scope"] = "Use INTERIOR, EXTERIOR or BOTH.";
            if (errors.Count > 0)
                return Results.Json(new { code = "VALIDATION_FAILED", message = "Check the filters.", errors }, statusCode: StatusCodes.Status400BadRequest);

            var list = await svc.ListAsync(new PackageCatalogFilter(collection, season, roomType, exteriorArea, style, parsed), ct);
            return Results.Ok(new { count = list.Count, packages = list.Select(ToDto) });
        }).AllowAnonymous();

        app.MapGet("/catalog/packages/{id:guid}", async (Guid id, IPackageCatalogService svc, CancellationToken ct) =>
            await svc.GetAsync(id, ct) is { } d
                ? Results.Ok(ToDto(d))
                : Results.Json(new { code = "PACKAGE_NOT_AVAILABLE", message = "This package is not available." }, statusCode: StatusCodes.Status404NotFound))
            .AllowAnonymous();
    }

    private static object ToDto(PackageCatalogEntry e) => new
    {
        id = e.Id, name = e.Name, collection = e.Collection, imageUrl = e.ImageUrl, altText = e.AltText, summary = e.Summary,
        fromPrice = new { interior = e.FromPrice.Interior, exterior = e.FromPrice.Exterior },
        defaultRooms = e.DefaultRooms, tiers = e.Tiers, roomTypes = e.RoomTypes, exteriorAreas = e.ExteriorAreas,
        interiorItems = e.InteriorItems, exteriorItems = e.ExteriorItems, bookable = true,
    };

    private static object ToDto(PackageCatalogDetail d) => new
    {
        id = d.Id, name = d.Name, collection = d.Collection, description = d.Description, imageUrl = d.ImageUrl, altText = d.AltText,
        defaultRooms = d.DefaultRooms, maxRooms = d.MaxRooms, configVersion = d.ConfigVersion,
        window = new { bookingOpens = d.BookingOpens, bookingCloses = d.BookingCloses },
        tiers = d.Tiers.Select(t => new { id = t.Id, code = t.Code, name = t.Name, description = t.Description, qualityRules = t.QualityRules }),
        parts = d.Parts.Select(p => new
        {
            kind = p.Kind,
            scopes = p.Scopes.Select(s => new
            {
                refId = s.RefId, name = s.Name, optional = s.Optional, optionalPrice = s.OptionalPrice,
                items = s.Items.Select(i => new
                {
                    catalogItemId = i.CatalogItemId, name = i.Name, unit = i.Unit,
                    perTier = i.PerTier.Select(t => new { tierId = t.TierId, quantity = t.Quantity, qualityNote = t.QualityNote }),
                }),
            }),
            prices = p.Prices.Select(x => new { tierId = x.TierId, basePrice = x.BasePrice, extraRoomPrice = x.ExtraRoomPrice }),
        }),
        addOns = d.AddOns.Select(a => new { id = a.Id, catalogItemId = a.CatalogItemId, name = a.Name, price = a.Price, maxQuantity = a.MaxQuantity }),
        restrictions = d.Restrictions,
    };
}
