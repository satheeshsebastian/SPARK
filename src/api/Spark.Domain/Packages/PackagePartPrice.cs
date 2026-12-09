namespace Spark.Domain.Packages;

/// <summary>Requested price of one part and tier (minor units). The extra-room price applies to the Interior part only.</summary>
public sealed record PriceDraft(PackagePartKind Part, Guid TierId, long BasePrice, long? ExtraRoomPrice, DateTimeOffset? EffectiveFrom);

/// <summary>
/// One versioned price row for a package part and tier (AC-024). Rows are never edited: a change appends a row with the next
/// <see cref="Version"/> and takes effect at <see cref="EffectiveFrom"/>.
/// </summary>
public sealed class PackagePartPrice
{
    private PackagePartPrice() { }

    public Guid Id { get; private set; }
    public Guid PackageId { get; private set; }
    public PackagePartKind Part { get; private set; }
    public Guid TierId { get; private set; }
    /// <summary>Base price in minor units (cents). For the Interior part it includes the default rooms.</summary>
    public long BasePrice { get; private set; }
    /// <summary>Price per additional room in minor units; Interior part only.</summary>
    public long? ExtraRoomPrice { get; private set; }
    public DateTimeOffset EffectiveFrom { get; private set; }
    public int Version { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Validates price drafts; messages keyed by <c>[index].field</c>.</summary>
    public static IReadOnlyDictionary<string, string> Validate(IReadOnlyList<PriceDraft>? drafts)
    {
        var e = new Dictionary<string, string>();
        if (drafts is null || drafts.Count == 0) { e["prices"] = "Provide at least one price."; return e; }
        for (var i = 0; i < drafts.Count; i++)
        {
            var d = drafts[i];
            if (d.TierId == Guid.Empty) e[$"[{i}].tierId"] = "Choose a tier.";
            if (d.BasePrice <= 0 || d.BasePrice > Package.MaxPriceMinor) e[$"[{i}].basePrice"] = "Price must be greater than zero (in cents).";
            if (d.Part == PackagePartKind.Exterior && d.ExtraRoomPrice is not null) e[$"[{i}].extraRoomPrice"] = "The extra-room price applies to the Interior part only.";
            else if (d.ExtraRoomPrice is < 0 or > Package.MaxPriceMinor) e[$"[{i}].extraRoomPrice"] = "Extra-room price must be zero or more (in cents).";
        }
        if (drafts.Select(d => (d.Part, d.TierId)).Distinct().Count() != drafts.Count) e["prices"] = "Each part and tier may appear only once.";
        return e;
    }

    internal static PackagePartPrice Next(Guid packageId, PriceDraft d, int version, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(), PackageId = packageId, Part = d.Part, TierId = d.TierId, BasePrice = d.BasePrice,
        ExtraRoomPrice = d.Part == PackagePartKind.Interior ? d.ExtraRoomPrice : null,
        EffectiveFrom = d.EffectiveFrom ?? now, Version = version, CreatedAt = now,
    };
}
