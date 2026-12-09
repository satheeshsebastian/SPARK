using System.Text.Json;

namespace Spark.Domain.Orders;

/// <summary>An amount in minor units of a currency (USD).</summary>
public sealed record SnapshotMoney(long Minor, string Currency = "USD");

/// <summary>One catalog item of the package as the order was bought: scope (room or area), name, SKU, quantity and quality note (AC-073).</summary>
public sealed record SnapshotItem(string Scope, string Item, string Sku, int Qty, string? QualityNote);

/// <summary>The interior part as bought: default and chosen rooms, room types, base, extra rooms with their unit price and the items (AC-073).</summary>
public sealed record SnapshotInterior(
    int DefaultRooms, int Rooms, IReadOnlyList<string> RoomTypes, SnapshotMoney Base, int ExtraRooms, SnapshotMoney ExtraRoomPrice,
    IReadOnlyList<SnapshotItem> Items);

/// <summary>The exterior part as bought: areas, base price and items.</summary>
public sealed record SnapshotExterior(IReadOnlyList<string> Areas, SnapshotMoney Base, IReadOnlyList<SnapshotItem> Items);

public sealed record SnapshotAddOn(string Item, int Qty, SnapshotMoney Price, SnapshotMoney Total);

public sealed record SnapshotDiscount(string Name, SnapshotMoney Amount);

public sealed record SnapshotTax(SnapshotMoney Amount, decimal? Rate, string? Jurisdiction);

/// <summary>One order line with the immutable snapshot of the package version it was bought as (AC-073, AC-074).</summary>
public sealed record SnapshotLine(
    Guid LineId, Guid PackageId, string PackageName, int PackageVersion, string Collection, string Season, int Year, string Tier, string Scope,
    IReadOnlyList<string> Parts, string Description, DateOnly? ServiceDate, string? HomeLabel, string? Recipient,
    SnapshotInterior? Interior, SnapshotExterior? Exterior, IReadOnlyList<SnapshotAddOn> AddOns, SnapshotMoney Price,
    IReadOnlyList<SnapshotDiscount> Discounts, SnapshotTax Tax, SnapshotMoney Total);

/// <summary>
/// The immutable order snapshot (contract orders v2): written once with the payment session, it is the only source for the order, its
/// receipt and its booking summary, never the live catalog. There is no update path.
/// </summary>
public sealed record OrderSnapshot(
    int SnapshotVersion, string ConfigVersion, string Currency, IReadOnlyList<SnapshotLine> Lines, SnapshotMoney Subtotal,
    SnapshotMoney DiscountTotal, SnapshotMoney PointsApplied, SnapshotMoney Fees, SnapshotMoney Tax, SnapshotMoney Total, string? TaxReference)
{
    /// <summary>Version of this snapshot layout.</summary>
    public const int CurrentVersion = 1;

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    /// <summary>Serializes the snapshot to the JSON that is stored.</summary>
    public string ToJson() => JsonSerializer.Serialize(this, Options);

    /// <summary>Reads a stored snapshot; null when the text is not a snapshot.</summary>
    public static OrderSnapshot? FromJson(string json)
    {
        try { return JsonSerializer.Deserialize<OrderSnapshot>(json, Options); }
        catch (JsonException) { return null; }
    }
}
