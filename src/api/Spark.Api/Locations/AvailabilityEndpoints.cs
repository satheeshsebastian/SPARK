using Spark.Api.Endpoints;
using Spark.Application.Customers;
using Spark.Application.Locations;

namespace Spark.Api.Locations;

/// <summary>
/// <c>GET /availability?postalCode=</c> (public, contract catalog v1) and <c>GET /me/homes/{id}/availability</c>
/// (customer session; the home must belong to the caller, otherwise 404).
/// </summary>
public sealed class AvailabilityEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapGet("/availability", async (string? postalCode, IAvailabilityService svc, CancellationToken ct) =>
            Results.Ok(ToDto(await svc.CheckPostalCodeAsync(postalCode, ct)))).AllowAnonymous();

        app.MapGet("/me/homes/{id:guid}/availability", async (Guid id, HttpContext http, ICustomerProfileService profiles, IAvailabilityService svc, CancellationToken ct) =>
        {
            var header = http.Request.Headers.Authorization.ToString();
            Guid? account = header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                ? await profiles.AuthenticateAsync(header["Bearer ".Length..].Trim(), ct)
                : null;
            if (account is null)
                return Results.Json(new { code = "UNAUTHENTICATED", message = "Sign in to continue." }, statusCode: StatusCodes.Status401Unauthorized);

            var r = await svc.CheckHomeAsync(account.Value, id, ct);
            return r.Outcome == AvailabilityOutcome.Ok
                ? Results.Ok(new { homeId = r.HomeId, availability = ToDto(r.Availability!) })
                : Results.Json(new { code = "NOT_FOUND", message = "We could not find that home." }, statusCode: StatusCodes.Status404NotFound);
        });
    }

    private static object ToDto(AvailabilityResult a) => new
    {
        serviceable = a.Serviceable,
        locationId = a.LocationId,
        locationName = a.LocationName,
        timeZone = a.TimeZone,
        nextBookableDate = a.NextBookableDate?.ToString("yyyy-MM-dd"),
        canCheckout = a.CanCheckout,
    };
}
