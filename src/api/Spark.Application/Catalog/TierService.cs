using Spark.Domain.Catalog;

namespace Spark.Application.Catalog;

public sealed record TierInput(string? Name, string? Description, string? QualityRules, string? Code = null);

public sealed record RoomTypeInput(string? Name, bool? Active = null);

public sealed record AddOnInput(Guid? CatalogItemId, long? Price, int? MaxQuantity, IReadOnlyList<Guid>? PackageIds, bool? Active = null);

public enum ConfigOutcome { Ok, Invalid, NotFound, Duplicate, InUse }

/// <summary>Outcome of a tier, room type or add-on write; <see cref="Packages"/> lists the published packages blocking a deactivation.</summary>
public sealed record ConfigResult<T>(
    ConfigOutcome Outcome,
    T? Value = default,
    IReadOnlyDictionary<string, string>? Errors = null,
    IReadOnlyList<PackageRef>? Packages = null) where T : class;

public interface ITierRepository
{
    Task<IReadOnlyList<Tier>> ListTiersAsync(CancellationToken ct = default);
    Task<Tier?> FindTierAsync(Guid id, CancellationToken ct = default);
    /// <summary>Saves new tiers and their audit entries in one unit of work.</summary>
    Task AddTiersAsync(IReadOnlyList<(Tier Tier, CatalogConfigAuditEntry Audit)> tiers, CancellationToken ct = default);
    Task SaveTierAsync(Tier tier, CatalogConfigAuditEntry audit, CancellationToken ct = default);

    Task<IReadOnlyList<RoomType>> ListRoomTypesAsync(AreaKind kind, CancellationToken ct = default);
    Task<RoomType?> FindRoomTypeAsync(Guid id, AreaKind kind, CancellationToken ct = default);
    Task<bool> RoomTypeNameExistsAsync(AreaKind kind, string name, Guid? exceptId, CancellationToken ct = default);
    Task AddRoomTypeAsync(RoomType roomType, CatalogConfigAuditEntry audit, CancellationToken ct = default);
    Task SaveRoomTypeAsync(RoomType roomType, CatalogConfigAuditEntry audit, CancellationToken ct = default);
    /// <summary>PUBLISHED packages that use the room type or area (empty until the package catalog, US-009, supplies the real lookup).</summary>
    Task<IReadOnlyList<PackageRef>> PublishedPackagesUsingRoomTypeAsync(Guid roomTypeId, CancellationToken ct = default);

    Task<IReadOnlyList<AddOn>> ListAddOnsAsync(CancellationToken ct = default);
    Task<AddOn?> FindAddOnAsync(Guid id, CancellationToken ct = default);
    Task<CatalogItem?> FindCatalogItemAsync(Guid id, CancellationToken ct = default);
    Task<bool> AddOnExistsForItemAsync(Guid catalogItemId, Guid? exceptId, CancellationToken ct = default);
    Task AddAddOnAsync(AddOn addOn, CatalogConfigAuditEntry audit, CancellationToken ct = default);
    Task SaveAddOnAsync(AddOn addOn, CatalogConfigAuditEntry audit, CancellationToken ct = default);
    /// <summary>Active add-ons allowed for the package: the lookup new quotes use (an add-on is offered only for its packages).</summary>
    Task<IReadOnlyList<AddOn>> AddOnsAllowedForPackageAsync(Guid packageId, CancellationToken ct = default);
}

public interface ITierService
{
    /// <summary>Lists the three tiers, creating any missing fixed tier with its default name first.</summary>
    Task<IReadOnlyList<Tier>> ListTiersAsync(Guid actorStaffId, CancellationToken ct = default);
    Task<ConfigResult<Tier>> CreateTierAsync(Guid actorStaffId, TierInput input, CancellationToken ct = default);
    Task<ConfigResult<Tier>> UpdateTierAsync(Guid actorStaffId, Guid id, TierInput input, CancellationToken ct = default);

    Task<IReadOnlyList<RoomType>> ListRoomTypesAsync(AreaKind kind, CancellationToken ct = default);
    Task<ConfigResult<RoomType>> CreateRoomTypeAsync(Guid actorStaffId, AreaKind kind, RoomTypeInput input, CancellationToken ct = default);
    Task<ConfigResult<RoomType>> UpdateRoomTypeAsync(Guid actorStaffId, AreaKind kind, Guid id, RoomTypeInput input, CancellationToken ct = default);

    Task<IReadOnlyList<AddOn>> ListAddOnsAsync(CancellationToken ct = default);
    Task<AddOn?> GetAddOnAsync(Guid id, CancellationToken ct = default);
    Task<ConfigResult<AddOn>> CreateAddOnAsync(Guid actorStaffId, AddOnInput input, CancellationToken ct = default);
    Task<ConfigResult<AddOn>> UpdateAddOnAsync(Guid actorStaffId, Guid id, AddOnInput input, CancellationToken ct = default);
    Task<IReadOnlyList<AddOn>> AddOnsForPackageAsync(Guid packageId, CancellationToken ct = default);
}

/// <summary>Tiers, room types, exterior areas and add-ons (UC-032; AC-017..AC-019). Authorization is done by the caller via the US-003 staff guard.</summary>
public sealed class TierService : ITierService, IApplicationService
{
    private readonly ITierRepository _repo;
    private readonly TimeProvider _time;

    public TierService(ITierRepository repo, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(repo);
        _repo = repo;
        _time = time ?? TimeProvider.System;
    }

    private static ConfigResult<T> Invalid<T>(IReadOnlyDictionary<string, string> errors) where T : class => new(ConfigOutcome.Invalid, Errors: errors);

    // ---- tiers (AC-017) -----------------------------------------------------------------------------------------

    public async Task<IReadOnlyList<Tier>> ListTiersAsync(Guid actorStaffId, CancellationToken ct = default)
    {
        var tiers = await _repo.ListTiersAsync(ct);
        var missing = Tier.FixedTiers.Where(f => tiers.All(t => t.Code != f.Code)).ToList();
        if (missing.Count > 0)
        {
            var now = _time.GetUtcNow();
            var created = missing.Select(f =>
            {
                var t = Tier.Create(f.Code, f.DefaultName, null, null);
                return (t, CatalogConfigAuditEntry.Record("TIER", t.Id, t.Version, "CREATED", actorStaffId, t.Name, now));
            }).ToList();
            await _repo.AddTiersAsync(created, ct);
            tiers = await _repo.ListTiersAsync(ct);
        }
        return tiers.OrderBy(t => t.SortOrder).ToList();
    }

    public async Task<ConfigResult<Tier>> CreateTierAsync(Guid actorStaffId, TierInput input, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var errors = new Dictionary<string, string>(Tier.Validate(input.Name, input.Description, input.QualityRules));
        var code = Tier.NormalizeCode(input.Code);
        if (code is null) errors["code"] = "Tier must be Essential, Signature or Premium.";
        if (errors.Count > 0) return Invalid<Tier>(errors);
        var existing = await _repo.ListTiersAsync(ct);
        if (existing.Any(t => t.Code == code)) return new ConfigResult<Tier>(ConfigOutcome.Duplicate);

        var tier = Tier.Create(code!, input.Name!, input.Description, input.QualityRules);
        await _repo.AddTiersAsync([(tier, CatalogConfigAuditEntry.Record("TIER", tier.Id, tier.Version, "CREATED", actorStaffId, tier.Name, _time.GetUtcNow()))], ct);
        return new ConfigResult<Tier>(ConfigOutcome.Ok, tier);
    }

    public async Task<ConfigResult<Tier>> UpdateTierAsync(Guid actorStaffId, Guid id, TierInput input, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var tier = await _repo.FindTierAsync(id, ct);
        if (tier is null) return new ConfigResult<Tier>(ConfigOutcome.NotFound);
        var errors = Tier.Validate(input.Name, input.Description, input.QualityRules);
        if (errors.Count > 0) return Invalid<Tier>(errors);
        var others = (await _repo.ListTiersAsync(ct)).Where(t => t.Id != id);
        if (others.Any(t => string.Equals(t.Name, input.Name!.Trim(), StringComparison.OrdinalIgnoreCase)))
            return Invalid<Tier>(new Dictionary<string, string> { ["name"] = "Another tier already uses this name." });

        tier.Update(input.Name!, input.Description, input.QualityRules);
        await _repo.SaveTierAsync(tier, CatalogConfigAuditEntry.Record("TIER", tier.Id, tier.Version, "UPDATED", actorStaffId, tier.Name, _time.GetUtcNow()), ct);
        return new ConfigResult<Tier>(ConfigOutcome.Ok, tier);
    }

    // ---- room types and exterior areas (AC-019) -----------------------------------------------------------------

    public Task<IReadOnlyList<RoomType>> ListRoomTypesAsync(AreaKind kind, CancellationToken ct = default) => _repo.ListRoomTypesAsync(kind, ct);

    private static string EntityType(AreaKind kind) => kind == AreaKind.Interior ? "ROOM_TYPE" : "EXTERIOR_AREA";

    public async Task<ConfigResult<RoomType>> CreateRoomTypeAsync(Guid actorStaffId, AreaKind kind, RoomTypeInput input, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (RoomType.ValidateName(input.Name) is { } error) return Invalid<RoomType>(new Dictionary<string, string> { ["name"] = error });
        if (await _repo.RoomTypeNameExistsAsync(kind, input.Name!.Trim(), null, ct)) return new ConfigResult<RoomType>(ConfigOutcome.Duplicate);

        var item = RoomType.Create(kind, input.Name!);
        await _repo.AddRoomTypeAsync(item, CatalogConfigAuditEntry.Record(EntityType(kind), item.Id, item.Version, "CREATED", actorStaffId, item.Name, _time.GetUtcNow()), ct);
        return new ConfigResult<RoomType>(ConfigOutcome.Ok, item);
    }

    public async Task<ConfigResult<RoomType>> UpdateRoomTypeAsync(Guid actorStaffId, AreaKind kind, Guid id, RoomTypeInput input, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var item = await _repo.FindRoomTypeAsync(id, kind, ct);
        if (item is null) return new ConfigResult<RoomType>(ConfigOutcome.NotFound);
        if (RoomType.ValidateName(input.Name) is { } error) return Invalid<RoomType>(new Dictionary<string, string> { ["name"] = error });
        if (await _repo.RoomTypeNameExistsAsync(kind, input.Name!.Trim(), id, ct)) return new ConfigResult<RoomType>(ConfigOutcome.Duplicate);

        var active = input.Active ?? item.Active;
        var deactivating = item.Active && !active;
        if (deactivating)
        {
            var packages = await _repo.PublishedPackagesUsingRoomTypeAsync(id, ct);
            if (packages.Count > 0) return new ConfigResult<RoomType>(ConfigOutcome.InUse, Packages: packages);
        }

        item.Update(input.Name!, active);
        var action = deactivating ? "DEACTIVATED" : "UPDATED";
        await _repo.SaveRoomTypeAsync(item, CatalogConfigAuditEntry.Record(EntityType(kind), item.Id, item.Version, action, actorStaffId, item.Name, _time.GetUtcNow()), ct);
        return new ConfigResult<RoomType>(ConfigOutcome.Ok, item);
    }

    // ---- add-ons (AC-018) ---------------------------------------------------------------------------------------

    public Task<IReadOnlyList<AddOn>> ListAddOnsAsync(CancellationToken ct = default) => _repo.ListAddOnsAsync(ct);

    public Task<AddOn?> GetAddOnAsync(Guid id, CancellationToken ct = default) => _repo.FindAddOnAsync(id, ct);

    public Task<IReadOnlyList<AddOn>> AddOnsForPackageAsync(Guid packageId, CancellationToken ct = default) => _repo.AddOnsAllowedForPackageAsync(packageId, ct);

    public async Task<ConfigResult<AddOn>> CreateAddOnAsync(Guid actorStaffId, AddOnInput input, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var errors = new Dictionary<string, string>(AddOn.Validate(input.CatalogItemId, input.Price, input.MaxQuantity, input.PackageIds));
        if (!errors.ContainsKey("catalogItemId"))
        {
            var item = await _repo.FindCatalogItemAsync(input.CatalogItemId!.Value, ct);
            if (item is null) errors["catalogItemId"] = "Catalog item not found.";
            else if (!item.Active) errors["catalogItemId"] = "Catalog item is retired.";
        }
        if (errors.Count > 0) return Invalid<AddOn>(errors);
        if (await _repo.AddOnExistsForItemAsync(input.CatalogItemId!.Value, null, ct)) return new ConfigResult<AddOn>(ConfigOutcome.Duplicate);

        var addOn = AddOn.Create(input.CatalogItemId.Value, input.Price!.Value, input.MaxQuantity!.Value, input.PackageIds ?? []);
        await _repo.AddAddOnAsync(addOn, CatalogConfigAuditEntry.Record("ADDON", addOn.Id, addOn.Version, "CREATED", actorStaffId, addOn.CatalogItemId.ToString("N"), _time.GetUtcNow()), ct);
        return new ConfigResult<AddOn>(ConfigOutcome.Ok, addOn);
    }

    public async Task<ConfigResult<AddOn>> UpdateAddOnAsync(Guid actorStaffId, Guid id, AddOnInput input, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var addOn = await _repo.FindAddOnAsync(id, ct);
        if (addOn is null) return new ConfigResult<AddOn>(ConfigOutcome.NotFound);
        // The catalog item of an add-on is fixed; the body may repeat it but not change it.
        var errors = new Dictionary<string, string>(AddOn.Validate(input.CatalogItemId ?? addOn.CatalogItemId, input.Price, input.MaxQuantity, input.PackageIds));
        if (input.CatalogItemId is { } cid && cid != addOn.CatalogItemId) errors["catalogItemId"] = "The catalog item of an add-on cannot be changed.";
        if (errors.Count > 0) return Invalid<AddOn>(errors);

        var active = input.Active ?? addOn.Active;
        addOn.Update(input.Price!.Value, input.MaxQuantity!.Value, input.PackageIds ?? addOn.PackageIds, active);
        await _repo.SaveAddOnAsync(addOn, CatalogConfigAuditEntry.Record("ADDON", addOn.Id, addOn.Version, active ? "UPDATED" : "DEACTIVATED", actorStaffId, addOn.CatalogItemId.ToString("N"), _time.GetUtcNow()), ct);
        return new ConfigResult<AddOn>(ConfigOutcome.Ok, addOn);
    }
}
