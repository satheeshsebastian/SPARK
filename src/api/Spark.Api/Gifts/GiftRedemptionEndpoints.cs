using Spark.Api.Endpoints;
using Spark.Application.Gifts;

namespace Spark.Api.Gifts;

/// <summary>
/// Gift redemption by the recipient (contract cart-checkout v2, UC-012). Anonymous: the unguessable link token is the credential.
/// <c>GET /gifts/{token}</c> returns the recipient view (404 unknown link, 410 expired or already redeemed; optional <c>?zip=</c> adds the
/// service-area check and the available dates); <c>POST /gifts/{token}/redeem</c> with <c>{ address, roomTypes, date }</c> creates the booking (AC-075, AC-076).
/// </summary>
public sealed class GiftRedemptionEndpoints : IEndpointModule
{
    public sealed record AddressBody(string? Street, string? City, string? Zip);

    public sealed record RedeemBody(AddressBody? Address, List<Guid>? RoomTypes, DateOnly? Date);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapGet("/gifts/{token}", async (string token, string? zip, IGiftRedemptionService svc, CancellationToken ct) =>
            ToResult(await svc.OpenAsync(token, zip, ct)));

        app.MapPost("/gifts/{token}/redeem", async (string token, RedeemBody? body, IGiftRedemptionService svc, CancellationToken ct) =>
            ToResult(await svc.RedeemAsync(token, body is null ? null : new GiftRedeemRequest(body.Address?.Street, body.Address?.City, body.Address?.Zip, body.RoomTypes, body.Date), ct)));
    }

    private static IResult ToResult(GiftRedeemResult r) => r.Outcome switch
    {
        GiftRedeemOutcome.Ok when r.Redemption is { } b => Results.Json(new
        {
            id = b.Id,
            giftId = b.GiftId,
            status = b.Status,
            locationName = b.LocationName,
            serviceDate = b.ServiceDate,
            address = new { street = b.Street, city = b.City, zip = b.Zip },
            roomTypes = b.RoomTypes,
        }, statusCode: StatusCodes.Status201Created),
        GiftRedeemOutcome.Ok when r.View is { } v => Results.Ok(new
        {
            senderName = v.SenderName,
            recipientName = v.RecipientName,
            packageName = v.PackageName,
            season = v.Season,
            year = v.Year,
            scope = v.Scope,
            tier = v.Tier,
            rooms = v.Rooms,
            message = v.Message,
            needsRoomTypes = v.NeedsRoomTypes,
            roomTypes = v.RoomTypes.Select(t => new { id = t.Id, name = t.Name }),
            serviceArea = v.ServiceArea is null ? null : new { serviceable = v.ServiceArea.Serviceable, locationName = v.ServiceArea.LocationName, dates = v.ServiceArea.Dates },
        }),
        GiftRedeemOutcome.Invalid => Results.Json(new { code = "VALIDATION_FAILED", message = "Check the highlighted fields.", errors = r.Errors }, statusCode: StatusCodes.Status400BadRequest),
        GiftRedeemOutcome.NotFound => Results.Json(new { code = "GIFT_LINK_INVALID", message = r.Message ?? "This gift link is not valid." }, statusCode: StatusCodes.Status404NotFound),
        GiftRedeemOutcome.Gone => Results.Json(new { code = "GIFT_LINK_UNUSABLE", message = r.Message ?? "This gift link cannot be used." }, statusCode: StatusCodes.Status410Gone),
        GiftRedeemOutcome.OutOfArea => Results.Json(new { code = "OUT_OF_SERVICE_AREA", message = r.Message }, statusCode: StatusCodes.Status422UnprocessableEntity),
        _ => Results.Json(new { code = "DATE_UNAVAILABLE", message = r.Message }, statusCode: StatusCodes.Status422UnprocessableEntity),
    };
}
