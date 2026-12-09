using System.Text.Json;
using System.Text.RegularExpressions;

namespace Spark.Domain.Gifts;

/// <summary>
/// The booking a recipient creates when redeeming a gift (UC-012; AC-075): the confirmed US service address, the serving location,
/// the room types chosen for the Interior part and the chosen service date. One gift has at most one redemption (unique per gift).
/// </summary>
public sealed partial class GiftRedemption
{
    public const string Booked = "BOOKED";
    public const int MaxStreetLength = 200;
    public const int MaxCityLength = 100;
    /// <summary>How long a sent gift link stays valid.</summary>
    public const int LinkValidDays = 365;

    private GiftRedemption() { }

    public Guid Id { get; private set; }
    public Guid GiftId { get; private set; }
    public Guid LocationId { get; private set; }
    public string LocationName { get; private set; } = "";
    public string Street { get; private set; } = "";
    public string City { get; private set; } = "";
    public string Zip { get; private set; } = "";
    public string RoomTypesJson { get; private set; } = "[]";
    public DateOnly ServiceDate { get; private set; }
    public string Status { get; private set; } = Booked;
    public DateTimeOffset CreatedUtc { get; private set; }

    public IReadOnlyList<Guid> RoomTypes => JsonSerializer.Deserialize<List<Guid>>(RoomTypesJson) ?? [];

    [GeneratedRegex(@"^\d{5}(-\d{4})?$")]
    private static partial Regex ZipPattern();

    /// <summary>The 5-digit ZIP of a US ZIP or ZIP+4, or null when it is not one.</summary>
    public static string? NormalizeZip(string? zip)
    {
        var z = zip?.Trim();
        return z is not null && ZipPattern().IsMatch(z) ? z[..5] : null;
    }

    /// <summary>True when the gift's package has an Interior part (scope INTERIOR or BOTH), so room types must be chosen.</summary>
    public static bool NeedsRoomTypes(string scope) => scope is "INTERIOR" or "BOTH";

    /// <summary>True when a gift sent at <paramref name="sentUtc"/> can still be redeemed at <paramref name="now"/>.</summary>
    public static bool IsLinkValid(DateTimeOffset? sentUtc, DateTimeOffset now) =>
        sentUtc is { } sent && now < sent.AddDays(LinkValidDays);

    /// <summary>Address field errors; empty when the address is a plausible US address.</summary>
    public static IReadOnlyDictionary<string, string> ValidateAddress(string? street, string? city, string? zip)
    {
        var e = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(street) || street.Trim().Length > MaxStreetLength) e["street"] = "Enter the service street address.";
        if (string.IsNullOrWhiteSpace(city) || city.Trim().Length > MaxCityLength) e["city"] = "Enter the city.";
        if (NormalizeZip(zip) is null) e["zip"] = "Enter a US ZIP code.";
        return e;
    }

    /// <summary>Creates the booking for a gift at a location.</summary>
    public static GiftRedemption Create(Guid giftId, Guid locationId, string locationName, string street, string city, string zip,
        IEnumerable<Guid> roomTypes, DateOnly serviceDate, DateTimeOffset now)
    {
        if (giftId == Guid.Empty || locationId == Guid.Empty) throw new ArgumentException("Gift and location are required.");
        var normalized = NormalizeZip(zip) ?? throw new ArgumentException("A US ZIP code is required.", nameof(zip));
        ArgumentException.ThrowIfNullOrWhiteSpace(street);
        ArgumentException.ThrowIfNullOrWhiteSpace(city);
        return new GiftRedemption
        {
            Id = Guid.NewGuid(),
            GiftId = giftId,
            LocationId = locationId,
            LocationName = locationName,
            Street = street.Trim(),
            City = city.Trim(),
            Zip = normalized,
            RoomTypesJson = JsonSerializer.Serialize(roomTypes),
            ServiceDate = serviceDate,
            Status = Booked,
            CreatedUtc = now,
        };
    }
}
