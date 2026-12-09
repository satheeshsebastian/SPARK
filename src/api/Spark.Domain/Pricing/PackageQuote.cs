namespace Spark.Domain.Pricing;

/// <summary>Interior part of a quoted line; all money in minor units (cents). The base already includes <c>IncludedRooms</c> rooms (AC-043).</summary>
public sealed record QuoteInterior(long Base, int Rooms, int IncludedRooms, int ExtraRooms, long ExtraRoomPrice, long ExtraRoomsTotal, long Total);

/// <summary>An optional exterior area charged on top of the exterior base.</summary>
public sealed record QuoteArea(Guid AreaId, string Name, long Price);

/// <summary>Exterior part of a quoted line: the base covers the included areas, optional areas are charged separately.</summary>
public sealed record QuoteExterior(long Base, IReadOnlyList<QuoteArea> OptionalAreas, long Total);

/// <summary>An add-on priced separately from the package parts (AC-041).</summary>
public sealed record QuoteAddOn(Guid AddOnId, string Name, int Qty, long UnitPrice, long Total);

/// <summary>One priced plan line. <c>Subtotal = Interior + Exterior + add-ons</c>.</summary>
public sealed record QuoteLine(
    string LineId, Guid PackageId, string Package, Guid TierId, string Tier,
    QuoteInterior? Interior, QuoteExterior? Exterior, IReadOnlyList<QuoteAddOn> AddOns, long Subtotal);

/// <summary>
/// A server-issued package quote (pricing contract, ADR-002): the authoritative price of a selection, kept for 15 minutes.
/// The itemized lines are stored as JSON so the quote can be shown again exactly as it was priced.
/// </summary>
public sealed class PackageQuote
{
    public const int LifetimeMinutes = 15;
    public const string UsdCurrency = "USD";

    private PackageQuote() { }

    /// <summary>Public id, <c>q_</c> plus a guid.</summary>
    public string Id { get; private set; } = "";
    public Guid AccountId { get; private set; }
    public string ConfigVersion { get; private set; } = "";
    public string Currency { get; private set; } = UsdCurrency;
    /// <summary>Sum of the line subtotals in minor units.</summary>
    public long SubtotalMinor { get; private set; }
    public long TotalDueMinor { get; private set; }
    public string LinesJson { get; private set; } = "[]";
    public DateTimeOffset CreatedUtc { get; private set; }
    public DateTimeOffset ExpiresUtc { get; private set; }

    /// <summary>Issues a quote for the account; the total due equals the subtotal until discounts, tax and loyalty exist.</summary>
    public static PackageQuote Issue(Guid accountId, string configVersion, long subtotalMinor, string linesJson, DateTimeOffset now)
    {
        if (accountId == Guid.Empty) throw new ArgumentException("Account is required.", nameof(accountId));
        if (subtotalMinor < 0) throw new ArgumentOutOfRangeException(nameof(subtotalMinor));
        return new PackageQuote
        {
            Id = "q_" + Guid.NewGuid().ToString("N"),
            AccountId = accountId,
            ConfigVersion = configVersion,
            SubtotalMinor = subtotalMinor,
            TotalDueMinor = subtotalMinor,
            LinesJson = linesJson,
            CreatedUtc = now,
            ExpiresUtc = now.AddMinutes(LifetimeMinutes),
        };
    }

    public bool IsExpired(DateTimeOffset now) => now >= ExpiresUtc;
}
