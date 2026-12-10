using Spark.Api.Endpoints;
using Spark.Application.Customers;
using Spark.Application.Personalization;
using Spark.Domain.Catalog;
using Spark.Domain.Personalization;

namespace Spark.Api.Personalization;

/// <summary>
/// <c>GET /me/home-feed</c> (contract catalog v1, UC-004). Deny by default: a customer session is required (401 otherwise) and the feed
/// is always built for the caller. <c>scope=all</c> lists every published package regardless of stated interests (AC-105).
/// </summary>
public sealed class HomeFeedEndpoints : IEndpointModule
{
    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapGet("/me/home-feed", async (string? scope, HttpContext http, ICustomerProfileService profiles, IHomeFeedService svc, CancellationToken ct) =>
        {
            var header = http.Request.Headers.Authorization.ToString();
            var account = header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                ? await profiles.AuthenticateAsync(header["Bearer ".Length..].Trim(), ct)
                : null;
            if (account is not { } id)
                return Results.Json(new { code = "UNAUTHENTICATED", message = "Sign in to continue." }, statusCode: StatusCodes.Status401Unauthorized);

            var parsed = HomeFeedScope.Matched;
            if (!string.IsNullOrWhiteSpace(scope) && (!Enum.TryParse(scope.Trim(), true, out parsed) || !Enum.IsDefined(parsed)))
                return Results.Json(new { code = "VALIDATION_FAILED", message = "Use MATCHED or ALL.", errors = new { scope = "Use MATCHED or ALL." } },
                    statusCode: StatusCodes.Status400BadRequest);

            var f = await svc.GetAsync(id, parsed, ct);
            var contact = await profiles.GetProfileAsync(id, ct);
            var firstName = contact.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
            return Results.Ok(new
            {
                firstName,
                newUser = f.NewUser,
                scope = f.Scope.ToString().ToUpperInvariant(),
                interests = new { roomTypes = f.Interests.RoomTypes, styles = f.Interests.Styles, colors = f.Interests.Colors },
                points = new { balance = f.Balance },
                offers = f.Offers.Select(o => new { id = o.Id, name = o.Name, points = o.Points, value = new { amount = o.ValueMinor / 100m, minor = o.ValueMinor, currency = "USD" } }),
                count = f.Packages.Count,
                packages = f.Packages.Select(ToDto),
            });
        });
    }

    private static object ToDto(PackageCatalogEntry e) => new
    {
        id = e.Id, name = e.Name, collection = e.Collection, imageUrl = e.ImageUrl, altText = e.AltText, summary = e.Summary,
        fromPrice = new { interior = e.FromPrice.Interior, exterior = e.FromPrice.Exterior },
        defaultRooms = e.DefaultRooms, tiers = e.Tiers, roomTypes = e.RoomTypes, exteriorAreas = e.ExteriorAreas,
    };
}
