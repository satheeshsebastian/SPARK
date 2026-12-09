namespace Spark.Domain.Plans;

/// <summary>
/// Pure room-count and price rules of the interior part (AC-036, AC-037, AC-038; pricing contract formula AC-043):
/// the base price already includes the package's default N rooms; each room above N adds the tier's extra-room price;
/// the count never goes below N or above the package maximum. All money is in minor units.
/// </summary>
public static class RoomRules
{
    public const string BelowDefault = "ROOMS_BELOW_DEFAULT";
    public const string AboveMax = "ROOMS_ABOVE_MAX";

    /// <summary>Rooms charged on top of the included ones.</summary>
    public static int ExtraRooms(int rooms, int defaultRooms) => Math.Max(0, rooms - defaultRooms);

    /// <summary>Total for the extra rooms at the tier's extra-room price.</summary>
    public static long ExtraRoomsTotal(int rooms, int defaultRooms, long extraRoomPrice) =>
        ExtraRooms(rooms, defaultRooms) * extraRoomPrice;

    /// <summary>Interior price: base (N rooms included) plus extra rooms.</summary>
    public static long InteriorPrice(long basePrice, int rooms, int defaultRooms, long extraRoomPrice) =>
        basePrice + ExtraRoomsTotal(rooms, defaultRooms, extraRoomPrice);

    /// <summary>Error code when the room count is outside [N, max]; null when allowed.</summary>
    public static string? Check(int rooms, int defaultRooms, int maxRooms) =>
        rooms < defaultRooms ? BelowDefault : rooms > maxRooms ? AboveMax : null;

    /// <summary>Customer-facing explanation of a room-count code (O-23: the price never decreases below the N included rooms).</summary>
    public static string Explain(string code, int defaultRooms, int maxRooms) => code switch
    {
        BelowDefault => $"{defaultRooms} rooms are included in the price, so the price does not decrease for fewer rooms.",
        AboveMax => $"Maximum is {maxRooms} rooms for this package.",
        _ => "Check the room count.",
    };
}
