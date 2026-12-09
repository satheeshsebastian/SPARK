using System.Text.Json;

namespace Spark.Domain.Cart;

/// <summary>
/// One package line of a customer's single cart (UC-010; AC-057, AC-060). A line is either for one of the customer's homes
/// (<see cref="HomeId"/>) or for a gift recipient (<see cref="RecipientName"/>), or both. Season and year come from the package's
/// season window when the line is added. The configuration (scope, tier, rooms, room types, areas, add-ons) is stored as chosen;
/// prices are never stored, they are always taken from the pricing engine so the cart cannot go stale (AC-059).
/// </summary>
public sealed class CartLine
{
    public const int MaxRecipientLength = 120;
    public const int MaxHomeLabelLength = 200;
    public const int MaxPackageNameLength = 200;
    public const int MaxLinesPerCart = 20;

    private CartLine() { }

    public Guid Id { get; private set; }
    public Guid AccountId { get; private set; }
    public Guid? HomeId { get; private set; }
    /// <summary>Snapshot of the home's display name when the line was added.</summary>
    public string? HomeLabel { get; private set; }
    public string? RecipientName { get; private set; }
    public Guid PackageId { get; private set; }
    public string PackageName { get; private set; } = "";
    /// <summary>Collection of the package: Fall, Spring, Christmas or Summer.</summary>
    public string Season { get; private set; } = "";
    public int Year { get; private set; }
    /// <summary>INTERIOR, EXTERIOR or BOTH.</summary>
    public string Scope { get; private set; } = "";
    public Guid? TierId { get; private set; }
    public int? Rooms { get; private set; }
    public string RoomTypesJson { get; private set; } = "[]";
    public string AreasJson { get; private set; } = "[]";
    public string AddOnsJson { get; private set; } = "[]";
    public DateTimeOffset CreatedUtc { get; private set; }

    public IReadOnlyList<Guid> RoomTypes => Deserialize<Guid>(RoomTypesJson);
    public IReadOnlyList<Guid> Areas => Deserialize<Guid>(AreasJson);
    public IReadOnlyList<CartAddOn> AddOns => Deserialize<CartAddOn>(AddOnsJson);

    /// <summary>Field errors for the owner of a line (home or recipient); empty when valid.</summary>
    public static IReadOnlyDictionary<string, string> ValidateOwner(Guid? homeId, string? recipientName)
    {
        var e = new Dictionary<string, string>();
        var hasHome = homeId is { } h && h != Guid.Empty;
        var name = recipientName?.Trim();
        if (!hasHome && string.IsNullOrEmpty(name)) e["homeId"] = "Choose a home or enter a gift recipient.";
        if (name is { Length: > MaxRecipientLength }) e["recipientName"] = $"Use at most {MaxRecipientLength} characters.";
        return e;
    }

    public static CartLine Create(Guid accountId, Guid? homeId, string? homeLabel, string? recipientName, Guid packageId, string packageName,
        string season, int year, string scope, Guid? tierId, int? rooms, IEnumerable<Guid> roomTypes, IEnumerable<Guid> areas,
        IEnumerable<CartAddOn> addOns, DateTimeOffset now)
    {
        if (accountId == Guid.Empty || packageId == Guid.Empty) throw new ArgumentException("Account and package are required.");
        var line = new CartLine { Id = Guid.NewGuid(), AccountId = accountId, CreatedUtc = now };
        line.Apply(homeId, homeLabel, recipientName, packageId, packageName, season, year, scope, tierId, rooms, roomTypes, areas, addOns);
        return line;
    }

    /// <summary>Replaces everything the customer chose for the line (edit).</summary>
    public void Apply(Guid? homeId, string? homeLabel, string? recipientName, Guid packageId, string packageName,
        string season, int year, string scope, Guid? tierId, int? rooms, IEnumerable<Guid> roomTypes, IEnumerable<Guid> areas,
        IEnumerable<CartAddOn> addOns)
    {
        HomeId = homeId is { } h && h != Guid.Empty ? h : null;
        HomeLabel = HomeId is null ? null : Clip(homeLabel, MaxHomeLabelLength);
        RecipientName = string.IsNullOrWhiteSpace(recipientName) ? null : Clip(recipientName, MaxRecipientLength);
        PackageId = packageId;
        PackageName = Clip(packageName, MaxPackageNameLength) is { Length: > 0 } n ? n : "Package";
        Season = season;
        Year = year;
        Scope = scope;
        TierId = tierId is { } t && t != Guid.Empty ? t : null;
        Rooms = rooms;
        RoomTypesJson = JsonSerializer.Serialize(roomTypes);
        AreasJson = JsonSerializer.Serialize(areas);
        AddOnsJson = JsonSerializer.Serialize(addOns);
    }

    private static string? Clip(string? value, int max)
    {
        var t = value?.Trim();
        return string.IsNullOrEmpty(t) ? null : t[..Math.Min(t.Length, max)];
    }

    private static List<T> Deserialize<T>(string json) => JsonSerializer.Deserialize<List<T>>(json) ?? [];
}

/// <summary>An add-on chosen for a cart line.</summary>
public sealed record CartAddOn(Guid AddOnId, int Qty);
