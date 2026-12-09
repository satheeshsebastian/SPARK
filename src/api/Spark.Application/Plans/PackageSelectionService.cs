using Spark.Application.Catalog;
using Spark.Application.Packages;
using Spark.Domain.Catalog;
using Spark.Domain.Packages;
using Spark.Domain.Plans;

namespace Spark.Application.Plans;

/// <summary>Requested configuration of a plan line; <c>Scope</c> is INTERIOR, EXTERIOR or BOTH.</summary>
public sealed record ConfigureRequest(string? Scope, Guid? TierId, int? Rooms, IReadOnlyList<Guid>? RoomTypeIds, IReadOnlyList<Guid>? AreaIds);

/// <summary>An optional exterior area added at its own price (minor units).</summary>
public sealed record AreaCharge(Guid AreaId, long Price);

/// <summary>Interior breakdown: base includes <c>IncludedRooms</c>; each extra room adds <c>ExtraRoomPrice</c> (AC-037).</summary>
public sealed record InteriorBreakdown(long Base, int Rooms, int IncludedRooms, int ExtraRooms, long ExtraRoomPrice, long ExtraRoomsTotal, long Total);

/// <summary>Exterior breakdown: base covers the included areas; optional areas are charged separately (AC-039).</summary>
public sealed record ExteriorBreakdown(long Base, IReadOnlyList<Guid> IncludedAreaIds, IReadOnlyList<AreaCharge> OptionalAreas, long Total);

/// <summary>Price preview of a configuration at the effective tier; <c>Subtotal</c> excludes add-ons and discounts.</summary>
public sealed record ConfigurationBreakdown(Guid? TierId, InteriorBreakdown? Interior, ExteriorBreakdown? Exterior, long Subtotal);

public enum ConfigurationOutcome { Ok, Invalid, NotFound, Rejected }

public sealed record ConfigurationResult(
    ConfigurationOutcome Outcome,
    PackageSelection? Selection = null,
    ConfigurationBreakdown? Breakdown = null,
    IReadOnlyDictionary<string, string>? Errors = null,
    string? Code = null,
    string? Message = null);

public interface IPackageSelectionRepository
{
    Task<PackageSelection?> FindByLineAsync(Guid accountId, Guid planLineId, CancellationToken ct = default);
    Task AddAsync(PackageSelection selection, CancellationToken ct = default);
    Task SaveAsync(PackageSelection selection, CancellationToken ct = default);
}

public interface IPackageSelectionService
{
    /// <summary>The saved configuration of the line with its price preview; <c>Selection</c> is null until configured.</summary>
    Task<ConfigurationResult> GetAsync(Guid accountId, Guid planId, Guid lineId, CancellationToken ct = default);

    /// <summary>Validates and stores the configuration of the line (AC-035..AC-039).</summary>
    Task<ConfigurationResult> SaveAsync(Guid accountId, Guid planId, Guid lineId, ConfigureRequest? request, CancellationToken ct = default);
}

/// <summary>
/// Package configuration (UC-029; AC-035..AC-039). Reuses plan lines (US-012), published packages with rooms, areas and prices (US-009)
/// and tiers (US-008). Always scoped to the authenticated account.
/// </summary>
public sealed class PackageSelectionService : IPackageSelectionService, IApplicationService
{
    private readonly IPackageSelectionRepository _selections;
    private readonly IPlanLineRepository _lines;
    private readonly IPackageRepository _packages;
    private readonly ITierRepository _tiers;
    private readonly TimeProvider _time;

    public PackageSelectionService(IPackageSelectionRepository selections, IPlanLineRepository lines, IPackageRepository packages,
        ITierRepository tiers, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(selections);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(packages);
        ArgumentNullException.ThrowIfNull(tiers);
        _selections = selections;
        _lines = lines;
        _packages = packages;
        _tiers = tiers;
        _time = time ?? TimeProvider.System;
    }

    public async Task<ConfigurationResult> GetAsync(Guid accountId, Guid planId, Guid lineId, CancellationToken ct = default)
    {
        var line = await _lines.FindAsync(accountId, planId, lineId, ct);
        if (line is null) return NotFound();
        var selection = await _selections.FindByLineAsync(accountId, lineId, ct);
        if (selection is null) return new ConfigurationResult(ConfigurationOutcome.Ok);
        var package = await _packages.FindAsync(line.PackageId, ct);
        var breakdown = package is null ? null : await PriceAsync(package, selection, ct);
        return new ConfigurationResult(ConfigurationOutcome.Ok, selection, breakdown);
    }

    public async Task<ConfigurationResult> SaveAsync(Guid accountId, Guid planId, Guid lineId, ConfigureRequest? request, CancellationToken ct = default)
    {
        var line = await _lines.FindAsync(accountId, planId, lineId, ct);
        if (line is null) return NotFound();
        if (ParseScope(request) is not { } scope)
            return Rejected("PART_REQUIRED", "Choose at least one part: interior, exterior or both.");

        var package = await _packages.FindAsync(line.PackageId, ct);
        if (package is null || !package.IsOrderable)
            return Rejected("PACKAGE_NOT_AVAILABLE", "This package is not available, so it cannot be configured.");

        var tiers = await _tiers.ListTiersAsync(ct);
        if (request!.TierId is { } t && t != Guid.Empty && tiers.All(x => x.Id != t))
            return Invalid(new Dictionary<string, string> { ["tierId"] = "Choose one of the service tiers." });

        var interior = scope is PartScope.Interior or PartScope.Both;
        var exterior = scope is PartScope.Exterior or PartScope.Both;
        int? rooms = null;
        var roomTypes = new List<Guid>();
        var areas = new List<Guid>();
        var errors = new Dictionary<string, string>();

        if (interior)
        {
            var part = package.Part(PackagePartKind.Interior);
            if (part.Scopes.Count == 0) return Rejected("PART_NOT_OFFERED", "This package has no interior rooms to configure.");
            rooms = request.Rooms ?? package.DefaultRooms; // AC-036: N preselected
            if (RoomRules.Check(rooms.Value, package.DefaultRooms, package.MaxRooms) is { } code)
                return Rejected(code, RoomRules.Explain(code, package.DefaultRooms, package.MaxRooms));
            roomTypes = (request.RoomTypeIds ?? []).ToList();
            var allowed = part.Scopes.Select(s => s.RefId).ToHashSet();
            if (roomTypes.Count != rooms) errors["roomTypeIds"] = $"Choose a room type for each of the {rooms} rooms.";
            else if (roomTypes.Any(r => !allowed.Contains(r))) errors["roomTypeIds"] = "Choose room types offered by this package.";
        }

        if (exterior)
        {
            var part = package.Part(PackagePartKind.Exterior);
            if (part.Scopes.Count == 0) return Rejected("PART_NOT_OFFERED", "This package has no exterior areas to configure.");
            var known = part.Scopes.Select(s => s.RefId).ToHashSet();
            var requested = (request.AreaIds ?? []).Distinct().ToList();
            if (requested.Any(a => !known.Contains(a))) errors["areaIds"] = "Choose areas offered by this package.";
            // Included areas are always part of the exterior; optional areas only when chosen (AC-039).
            areas = part.Scopes.Where(s => !s.Optional || requested.Contains(s.RefId)).Select(s => s.RefId).ToList();
        }

        if (errors.Count > 0) return Invalid(errors);

        var now = _time.GetUtcNow();
        var existing = await _selections.FindByLineAsync(accountId, lineId, ct);
        if (existing is null)
        {
            existing = PackageSelection.Create(lineId, accountId, scope, request.TierId, rooms, roomTypes, areas, now);
            await _selections.AddAsync(existing, ct);
        }
        else
        {
            existing.Apply(scope, request.TierId, rooms, roomTypes, areas, now);
            await _selections.SaveAsync(existing, ct);
        }
        return new ConfigurationResult(ConfigurationOutcome.Ok, existing, await PriceAsync(package, existing, ct));
    }

    /// <summary>Effective tier: the chosen one, else the middle tier (Signature); prices in force now.</summary>
    private async Task<ConfigurationBreakdown> PriceAsync(Package package, PackageSelection s, CancellationToken ct)
    {
        var tiers = (await _tiers.ListTiersAsync(ct)).OrderBy(t => t.SortOrder).ToList();
        Guid? tierId = s.TierId ?? (tiers.Count == 0 ? null : tiers[tiers.Count / 2].Id);
        var at = _time.GetUtcNow();
        InteriorBreakdown? interior = null;
        ExteriorBreakdown? exterior = null;

        if (s.HasInterior && s.Rooms is { } rooms && tierId is { } ti && package.PriceAt(PackagePartKind.Interior, ti, at) is { } ip)
        {
            var extra = ip.ExtraRoomPrice ?? 0;
            interior = new InteriorBreakdown(ip.BasePrice, rooms, package.DefaultRooms, RoomRules.ExtraRooms(rooms, package.DefaultRooms), extra,
                RoomRules.ExtraRoomsTotal(rooms, package.DefaultRooms, extra), RoomRules.InteriorPrice(ip.BasePrice, rooms, package.DefaultRooms, extra));
        }

        if (s.HasExterior && tierId is { } te && package.PriceAt(PackagePartKind.Exterior, te, at) is { } ep)
        {
            var scopes = package.Part(PackagePartKind.Exterior).Scopes;
            var included = scopes.Where(x => !x.Optional).Select(x => x.RefId).ToList();
            var optional = scopes.Where(x => x.Optional && s.AreaIds.Contains(x.RefId)).Select(x => new AreaCharge(x.RefId, x.OptionalPrice ?? 0)).ToList();
            exterior = new ExteriorBreakdown(ep.BasePrice, included, optional, ep.BasePrice + optional.Sum(o => o.Price));
        }

        return new ConfigurationBreakdown(tierId, interior, exterior, (interior?.Total ?? 0) + (exterior?.Total ?? 0));
    }

    private static PartScope? ParseScope(ConfigureRequest? r) => r is null ? null : PackageSelection.ParseScope(r.Scope);

    private static ConfigurationResult NotFound() =>
        new(ConfigurationOutcome.NotFound, Code: "NOT_FOUND", Message: "We could not find that plan line.");

    private static ConfigurationResult Rejected(string code, string message) =>
        new(ConfigurationOutcome.Rejected, Code: code, Message: message);

    private static ConfigurationResult Invalid(IReadOnlyDictionary<string, string> errors) =>
        new(ConfigurationOutcome.Invalid, Errors: errors);
}
