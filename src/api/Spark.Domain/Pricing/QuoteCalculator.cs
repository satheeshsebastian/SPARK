using Spark.Domain.Catalog;
using Spark.Domain.Packages;
using Spark.Domain.Plans;

namespace Spark.Domain.Pricing;

/// <summary>A requested add-on: which one and how many.</summary>
public sealed record AddOnRequest(Guid AddOnId, int Qty);

/// <summary>Outcome of pricing one line: a priced line, a contract error <c>Code</c> (422) or field <c>Errors</c> (400).</summary>
public sealed record QuoteCalcResult(QuoteLine? Line, string? Code = null, string? Message = null, IReadOnlyDictionary<string, string>? Errors = null);

/// <summary>
/// The single pricing function (ADR-002, AC-043):
/// <c>price = Interior(base + max(0, rooms - N) x extraRoom) + Exterior(base + optional areas) + add-ons</c>, all at the chosen tier.
/// Pure and deterministic: the same inputs always give the same price. Money is in minor units.
/// </summary>
public static class QuoteCalculator
{
    public const string PartRequired = "PART_REQUIRED";
    public const string PartNotOffered = "PART_NOT_OFFERED";
    public const string AddOnNotAllowed = "ADDON_NOT_ALLOWED";
    public const string AddOnAboveMax = "ADDON_ABOVE_MAX";
    public const string PackageNotAvailable = "PACKAGE_NOT_AVAILABLE";

    /// <summary>Prices one line at <paramref name="at"/>. <paramref name="allowedAddOns"/> are the add-ons offered for the package.</summary>
    public static QuoteCalcResult PriceLine(
        string lineId, Package package, Tier tier, PartScope scope, int? rooms,
        IReadOnlyCollection<Guid> roomTypeIds, IReadOnlyCollection<Guid> areaIds,
        IReadOnlyList<AddOn> allowedAddOns, IReadOnlyList<AddOnRequest> addOns,
        IReadOnlyDictionary<Guid, string> areaNames, IReadOnlyDictionary<Guid, string> addOnNames, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(tier);
        if (!package.IsOrderable)
            return Fail(PackageNotAvailable, "This package is not available, so it cannot be priced.");

        var errors = new Dictionary<string, string>();
        QuoteInterior? interior = null;
        QuoteExterior? exterior = null;

        if (scope is PartScope.Interior or PartScope.Both)
        {
            var part = package.Part(PackagePartKind.Interior);
            if (part.Scopes.Count == 0) return Fail(PartNotOffered, "This package has no interior rooms to price.");
            var count = rooms ?? package.DefaultRooms;
            if (RoomRules.Check(count, package.DefaultRooms, package.MaxRooms) is { } code)
                return Fail(code, RoomRules.Explain(code, package.DefaultRooms, package.MaxRooms));
            var allowed = part.Scopes.Select(s => s.RefId).ToHashSet();
            if (roomTypeIds.Count != count) errors["roomTypes"] = $"Choose a room type for each of the {count} rooms.";
            else if (roomTypeIds.Any(r => !allowed.Contains(r))) errors["roomTypes"] = "Choose room types offered by this package.";
            if (package.PriceAt(PackagePartKind.Interior, tier.Id, at) is not { } ip)
                return Fail(PackageNotAvailable, $"No interior price is set for the {tier.Name} tier.");
            var extra = ip.ExtraRoomPrice ?? 0;
            interior = new QuoteInterior(ip.BasePrice, count, package.DefaultRooms, RoomRules.ExtraRooms(count, package.DefaultRooms), extra,
                RoomRules.ExtraRoomsTotal(count, package.DefaultRooms, extra), RoomRules.InteriorPrice(ip.BasePrice, count, package.DefaultRooms, extra));
        }

        if (scope is PartScope.Exterior or PartScope.Both)
        {
            var part = package.Part(PackagePartKind.Exterior);
            if (part.Scopes.Count == 0) return Fail(PartNotOffered, "This package has no exterior areas to price.");
            var known = part.Scopes.Select(s => s.RefId).ToHashSet();
            var requested = areaIds.Distinct().ToList();
            if (requested.Any(a => !known.Contains(a))) errors["areas"] = "Choose areas offered by this package.";
            if (package.PriceAt(PackagePartKind.Exterior, tier.Id, at) is not { } ep)
                return Fail(PackageNotAvailable, $"No exterior price is set for the {tier.Name} tier.");
            var optional = part.Scopes.Where(s => s.Optional && requested.Contains(s.RefId))
                .Select(s => new QuoteArea(s.RefId, areaNames.TryGetValue(s.RefId, out var n) ? n : "Area", s.OptionalPrice ?? 0))
                .OrderBy(a => a.Name, StringComparer.Ordinal).ThenBy(a => a.AreaId).ToList();
            exterior = new QuoteExterior(ep.BasePrice, optional, ep.BasePrice + optional.Sum(a => a.Price));
        }

        var priced = new List<QuoteAddOn>();
        var seen = new HashSet<Guid>();
        foreach (var request in addOns)
        {
            var addOn = allowedAddOns.FirstOrDefault(a => a.Id == request.AddOnId && a.IsAllowedFor(package.Id));
            if (addOn is null) return Fail(AddOnNotAllowed, "That add-on is not available for this package.");
            if (!seen.Add(addOn.Id)) { errors["addOns"] = "Each add-on may be listed once."; continue; }
            if (request.Qty < 1) { errors["addOns"] = "Add-on quantity must be at least 1."; continue; }
            if (request.Qty > addOn.MaxQuantity)
                return Fail(AddOnAboveMax, $"At most {addOn.MaxQuantity} of this add-on can be added.");
            priced.Add(new QuoteAddOn(addOn.Id, addOnNames.TryGetValue(addOn.CatalogItemId, out var name) ? name : "Add-on",
                request.Qty, addOn.Price, request.Qty * addOn.Price));
        }

        if (errors.Count > 0) return new QuoteCalcResult(null, Errors: errors);

        priced = priced.OrderBy(a => a.Name, StringComparer.Ordinal).ThenBy(a => a.AddOnId).ToList();
        var subtotal = (interior?.Total ?? 0) + (exterior?.Total ?? 0) + priced.Sum(a => a.Total);
        return new QuoteCalcResult(new QuoteLine(lineId, package.Id, package.Name, tier.Id, tier.Code, interior, exterior, priced, subtotal));
    }

    private static QuoteCalcResult Fail(string code, string message) => new(null, code, message);
}
