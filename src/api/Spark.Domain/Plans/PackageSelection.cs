namespace Spark.Domain.Plans;

/// <summary>Which parts of the package the customer wants (AC-035): interior only, exterior only or both.</summary>
public enum PartScope { Interior = 0, Exterior = 1, Both = 2 }

/// <summary>
/// The configuration of one plan line (UC-029): chosen parts, optional tier, room count and room types for the interior,
/// and chosen exterior areas. An unselected part keeps no data, so it adds no items or price (AC-035).
/// </summary>
public sealed class PackageSelection
{
    public const int MaxListLength = 60;

    private PackageSelection() { }

    public Guid Id { get; private set; }
    public Guid PlanLineId { get; private set; }
    public Guid AccountId { get; private set; }
    public PartScope Scope { get; private set; }
    public Guid? TierId { get; private set; }
    /// <summary>Room count; null when the interior is not selected.</summary>
    public int? Rooms { get; private set; }
    /// <summary>One room type per room, in room order; empty when the interior is not selected.</summary>
    public List<Guid> RoomTypeIds { get; private set; } = [];
    /// <summary>Chosen exterior areas (included and optional); empty when the exterior is not selected.</summary>
    public List<Guid> AreaIds { get; private set; } = [];
    public DateTimeOffset UpdatedUtc { get; private set; }

    public bool HasInterior => Scope is PartScope.Interior or PartScope.Both;
    public bool HasExterior => Scope is PartScope.Exterior or PartScope.Both;

    /// <summary>Parses INTERIOR, EXTERIOR or BOTH (case-insensitive); null when missing or unknown.</summary>
    public static PartScope? ParseScope(string? value) => value?.Trim().ToUpperInvariant() switch
    {
        "INTERIOR" => PartScope.Interior,
        "EXTERIOR" => PartScope.Exterior,
        "BOTH" => PartScope.Both,
        _ => null,
    };

    public static string ScopeName(PartScope scope) => scope.ToString().ToUpperInvariant();

    public static PackageSelection Create(Guid planLineId, Guid accountId, PartScope scope, Guid? tierId, int? rooms,
        IEnumerable<Guid> roomTypeIds, IEnumerable<Guid> areaIds, DateTimeOffset now)
    {
        if (planLineId == Guid.Empty || accountId == Guid.Empty) throw new ArgumentException("Plan line and account are required.");
        var s = new PackageSelection { Id = Guid.NewGuid(), PlanLineId = planLineId, AccountId = accountId };
        s.Apply(scope, tierId, rooms, roomTypeIds, areaIds, now);
        return s;
    }

    /// <summary>Replaces the configuration; data of an unselected part is dropped.</summary>
    public void Apply(PartScope scope, Guid? tierId, int? rooms, IEnumerable<Guid> roomTypeIds, IEnumerable<Guid> areaIds, DateTimeOffset now)
    {
        Scope = scope;
        TierId = tierId == Guid.Empty ? null : tierId;
        var interior = scope is PartScope.Interior or PartScope.Both;
        var exterior = scope is PartScope.Exterior or PartScope.Both;
        if (interior && (rooms is null or < 1)) throw new ArgumentException("Rooms are required for the interior part.");
        Rooms = interior ? rooms : null;
        RoomTypeIds = interior ? roomTypeIds.Take(MaxListLength).ToList() : [];
        AreaIds = exterior ? areaIds.Distinct().Take(MaxListLength).ToList() : [];
        UpdatedUtc = now;
    }
}
