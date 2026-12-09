using Spark.Application.Catalog;
using Spark.Application.Packages;
using Spark.Domain.Catalog;

namespace Spark.Application.Admin.Packages;

/// <summary>
/// Supplies the real "in use by published packages" protection that the frozen US-007 and US-008 repositories stub with empty lists
/// (ITEM_IN_USE and ROOM_TYPE_IN_USE). It wraps the original <see cref="CatalogItemService"/>: when an active item is being retired it first asks
/// <see cref="IPackageRepository"/>, otherwise it delegates unchanged. Registered by the IApplicationService scan of this assembly. The scan
/// registers every implementer and the last one wins; the compiler emits namespaces of this assembly in reverse alphabetical order, so this
/// namespace (<c>Admin.Packages</c>, sorting before <c>Catalog</c>) is scanned after the original services. That order is a compiler
/// behaviour, not a contract: <c>PackageApiTests.Wiring_*</c> fails if it ever changes.
/// </summary>
public sealed class PackageAwareCatalogItemService : ICatalogItemService, IApplicationService
{
    private readonly CatalogItemService _inner;
    private readonly ICatalogItemRepository _items;
    private readonly IPackageRepository _packages;

    public PackageAwareCatalogItemService(ICatalogItemRepository items, IPackageRepository packages, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(packages);
        _items = items;
        _packages = packages;
        _inner = new CatalogItemService(items, time);
    }

    public Task<IReadOnlyList<CatalogItem>> ListAsync(CancellationToken ct = default) => _inner.ListAsync(ct);

    public Task<CatalogItem?> GetAsync(Guid id, CancellationToken ct = default) => _inner.GetAsync(id, ct);

    public Task<CatalogItemResult> CreateAsync(Guid actorStaffId, CatalogItemInput input, CancellationToken ct = default) =>
        _inner.CreateAsync(actorStaffId, input, ct);

    public async Task<CatalogItemResult> UpdateAsync(Guid actorStaffId, Guid id, CatalogItemInput input, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.Active == false && await _items.FindAsync(id, ct) is { Active: true })
        {
            var packages = await _packages.PublishedUsingItemAsync(id, ct);
            if (packages.Count > 0) return new CatalogItemResult(CatalogItemOutcome.ItemInUse, Packages: packages);
        }
        return await _inner.UpdateAsync(actorStaffId, id, input, ct);
    }
}

/// <summary>See <see cref="PackageAwareCatalogItemService"/>: the same protection when a room type or exterior area is deactivated (ROOM_TYPE_IN_USE).</summary>
public sealed class PackageAwareTierService : ITierService, IApplicationService
{
    private readonly TierService _inner;
    private readonly ITierRepository _config;
    private readonly IPackageRepository _packages;

    public PackageAwareTierService(ITierRepository config, IPackageRepository packages, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(packages);
        _config = config;
        _packages = packages;
        _inner = new TierService(config, time);
    }

    public Task<IReadOnlyList<Tier>> ListTiersAsync(Guid actorStaffId, CancellationToken ct = default) => _inner.ListTiersAsync(actorStaffId, ct);
    public Task<ConfigResult<Tier>> CreateTierAsync(Guid actorStaffId, TierInput input, CancellationToken ct = default) => _inner.CreateTierAsync(actorStaffId, input, ct);
    public Task<ConfigResult<Tier>> UpdateTierAsync(Guid actorStaffId, Guid id, TierInput input, CancellationToken ct = default) => _inner.UpdateTierAsync(actorStaffId, id, input, ct);
    public Task<IReadOnlyList<RoomType>> ListRoomTypesAsync(AreaKind kind, CancellationToken ct = default) => _inner.ListRoomTypesAsync(kind, ct);
    public Task<ConfigResult<RoomType>> CreateRoomTypeAsync(Guid actorStaffId, AreaKind kind, RoomTypeInput input, CancellationToken ct = default) =>
        _inner.CreateRoomTypeAsync(actorStaffId, kind, input, ct);

    public async Task<ConfigResult<RoomType>> UpdateRoomTypeAsync(Guid actorStaffId, AreaKind kind, Guid id, RoomTypeInput input, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.Active == false && await _config.FindRoomTypeAsync(id, kind, ct) is { Active: true })
        {
            var packages = await _packages.PublishedUsingScopeAsync(id, ct);
            if (packages.Count > 0) return new ConfigResult<RoomType>(ConfigOutcome.InUse, Packages: packages);
        }
        return await _inner.UpdateRoomTypeAsync(actorStaffId, kind, id, input, ct);
    }

    public Task<IReadOnlyList<AddOn>> ListAddOnsAsync(CancellationToken ct = default) => _inner.ListAddOnsAsync(ct);
    public Task<AddOn?> GetAddOnAsync(Guid id, CancellationToken ct = default) => _inner.GetAddOnAsync(id, ct);
    public Task<ConfigResult<AddOn>> CreateAddOnAsync(Guid actorStaffId, AddOnInput input, CancellationToken ct = default) => _inner.CreateAddOnAsync(actorStaffId, input, ct);
    public Task<ConfigResult<AddOn>> UpdateAddOnAsync(Guid actorStaffId, Guid id, AddOnInput input, CancellationToken ct = default) => _inner.UpdateAddOnAsync(actorStaffId, id, input, ct);
    public Task<IReadOnlyList<AddOn>> AddOnsForPackageAsync(Guid packageId, CancellationToken ct = default) => _inner.AddOnsForPackageAsync(packageId, ct);
}
