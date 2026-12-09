using Spark.Application.AdminCatalog;
using Spark.Application.Catalog;
using Spark.Domain.Catalog;
using Spark.Domain.Packages;

namespace Spark.Application.Packages;

/// <summary>Basics of a package (contract: name, collection, defaultRooms N, maxRooms, seasonWindowId, description, image + alt text).</summary>
public sealed record PackageInput(
    string? Name, string? Collection, int? DefaultRooms, int? MaxRooms, Guid? SeasonWindowId, string? Description, string? ImageUrl, string? ImageAlt);

public enum PackageOutcome { Ok, Invalid, NotFound, Incomplete, InvalidState }

/// <summary>Result of a package operation; <see cref="Missing"/> lists what blocks publishing (422 PACKAGE_INCOMPLETE).</summary>
public sealed record PackageResult(
    PackageOutcome Outcome,
    Package? Package = null,
    IReadOnlyDictionary<string, string>? Errors = null,
    IReadOnlyList<string>? Missing = null);

public interface IPackageRepository
{
    /// <summary>All packages without their parts (summary list).</summary>
    Task<IReadOnlyList<Package>> ListAsync(CancellationToken ct = default);
    /// <summary>One package with parts, scopes, items and price rows, tracked for update.</summary>
    Task<Package?> FindAsync(Guid id, CancellationToken ct = default);
    /// <summary>PUBLISHED packages with all contents (read-only): what the catalog and the quote read.</summary>
    Task<IReadOnlyList<Package>> ListPublishedAsync(CancellationToken ct = default);
    Task AddAsync(Package package, PackageAuditEntry audit, CancellationToken ct = default);
    Task SaveAsync(Package package, PackageAuditEntry audit, CancellationToken ct = default);
    /// <summary>PUBLISHED packages whose parts include the catalog item (the real ITEM_IN_USE lookup).</summary>
    Task<IReadOnlyList<PackageRef>> PublishedUsingItemAsync(Guid catalogItemId, CancellationToken ct = default);
    /// <summary>PUBLISHED packages whose parts include the room type or exterior area (the real ROOM_TYPE_IN_USE lookup).</summary>
    Task<IReadOnlyList<PackageRef>> PublishedUsingScopeAsync(Guid roomTypeOrAreaId, CancellationToken ct = default);
}

public interface IPackageService
{
    Task<IReadOnlyList<Package>> ListAsync(CancellationToken ct = default);
    Task<Package?> GetAsync(Guid id, CancellationToken ct = default);
    /// <summary>Packages shown in the catalog and offered to the assistant and new quotes: PUBLISHED only.</summary>
    Task<IReadOnlyList<Package>> ListPublishedAsync(CancellationToken ct = default);
    Task<PackageResult> CreateAsync(Guid actorStaffId, PackageInput input, CancellationToken ct = default);
    Task<PackageResult> UpdateAsync(Guid actorStaffId, Guid id, PackageInput input, CancellationToken ct = default);
    Task<PackageResult> SavePartAsync(Guid actorStaffId, Guid id, PackagePartKind kind, IReadOnlyList<ScopeDraft>? scopes, CancellationToken ct = default);
    Task<PackageResult> SavePricesAsync(Guid actorStaffId, Guid id, IReadOnlyList<PriceDraft>? prices, CancellationToken ct = default);
    Task<PackageResult> PublishAsync(Guid actorStaffId, Guid id, CancellationToken ct = default);
    Task<PackageResult> RetireAsync(Guid actorStaffId, Guid id, CancellationToken ct = default);
}

/// <summary>Package administration (UC-031; AC-020..AC-026). Authorization is done by the caller via the US-003 staff guard.</summary>
public sealed class PackageService : IPackageService, IApplicationService
{
    private readonly IPackageRepository _repo;
    private readonly ITierService _tiers;
    private readonly ITierRepository _catalogConfig;
    private readonly ICatalogItemRepository _items;
    private readonly ISeasonRepository _seasons;
    private readonly TimeProvider _time;

    public PackageService(IPackageRepository repo, ITierService tiers, ITierRepository catalogConfig, ICatalogItemRepository items,
        ISeasonRepository seasons, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(repo);
        ArgumentNullException.ThrowIfNull(tiers);
        ArgumentNullException.ThrowIfNull(catalogConfig);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(seasons);
        _repo = repo;
        _tiers = tiers;
        _catalogConfig = catalogConfig;
        _items = items;
        _seasons = seasons;
        _time = time ?? TimeProvider.System;
    }

    private static PackageResult Invalid(IReadOnlyDictionary<string, string> errors) => new(PackageOutcome.Invalid, Errors: errors);

    public async Task<IReadOnlyList<Package>> ListAsync(CancellationToken ct = default) =>
        (await _repo.ListAsync(ct)).OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();

    public Task<Package?> GetAsync(Guid id, CancellationToken ct = default) => _repo.FindAsync(id, ct);

    public Task<IReadOnlyList<Package>> ListPublishedAsync(CancellationToken ct = default) => _repo.ListPublishedAsync(ct);

    public async Task<PackageResult> CreateAsync(Guid actorStaffId, PackageInput input, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var errors = await ValidateBasicsAsync(input, ct);
        if (errors.Count > 0) return Invalid(errors);

        var package = Package.Create(input.Name!, input.Collection!, input.DefaultRooms!.Value, input.MaxRooms!.Value, input.SeasonWindowId,
            input.Description, input.ImageUrl, input.ImageAlt);
        await _repo.AddAsync(package, PackageAuditEntry.Record(package, "CREATED", actorStaffId, _time.GetUtcNow()), ct);
        return new PackageResult(PackageOutcome.Ok, package);
    }

    public async Task<PackageResult> UpdateAsync(Guid actorStaffId, Guid id, PackageInput input, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var package = await _repo.FindAsync(id, ct);
        if (package is null) return new PackageResult(PackageOutcome.NotFound);
        if (package.Status == PackageStatus.Retired) return new PackageResult(PackageOutcome.InvalidState);
        var errors = await ValidateBasicsAsync(input, ct);
        if (errors.Count > 0) return Invalid(errors);

        package.UpdateBasics(input.Name!, input.Collection!, input.DefaultRooms!.Value, input.MaxRooms!.Value, input.SeasonWindowId,
            input.Description, input.ImageUrl, input.ImageAlt);
        return await SaveEditedAsync(actorStaffId, package, "UPDATED", ct);
    }

    public async Task<PackageResult> SavePartAsync(Guid actorStaffId, Guid id, PackagePartKind kind, IReadOnlyList<ScopeDraft>? scopes, CancellationToken ct = default)
    {
        var package = await _repo.FindAsync(id, ct);
        if (package is null) return new PackageResult(PackageOutcome.NotFound);
        if (package.Status == PackageStatus.Retired) return new PackageResult(PackageOutcome.InvalidState);
        var errors = new Dictionary<string, string>(PackagePart.Validate(kind, scopes));
        if (errors.Count == 0) await CheckReferencesAsync(actorStaffId, kind, scopes!, errors, ct);
        if (errors.Count > 0) return Invalid(errors);

        package.ReplacePart(kind, scopes!);
        return await SaveEditedAsync(actorStaffId, package, "PART_SAVED", ct);
    }

    public async Task<PackageResult> SavePricesAsync(Guid actorStaffId, Guid id, IReadOnlyList<PriceDraft>? prices, CancellationToken ct = default)
    {
        var package = await _repo.FindAsync(id, ct);
        if (package is null) return new PackageResult(PackageOutcome.NotFound);
        if (package.Status == PackageStatus.Retired) return new PackageResult(PackageOutcome.InvalidState);
        var errors = new Dictionary<string, string>(PackagePartPrice.Validate(prices));
        if (errors.Count == 0)
        {
            var tierIds = (await _tiers.ListTiersAsync(actorStaffId, ct)).Select(t => t.Id).ToHashSet();
            for (var i = 0; i < prices!.Count; i++)
                if (!tierIds.Contains(prices[i].TierId)) errors[$"[{i}].tierId"] = "Tier not found.";
        }
        if (errors.Count > 0) return Invalid(errors);

        package.SetPrices(prices!, _time.GetUtcNow());
        return await SaveEditedAsync(actorStaffId, package, "PRICES_SAVED", ct);
    }

    public async Task<PackageResult> PublishAsync(Guid actorStaffId, Guid id, CancellationToken ct = default)
    {
        var package = await _repo.FindAsync(id, ct);
        if (package is null) return new PackageResult(PackageOutcome.NotFound);
        if (package.Status != PackageStatus.Draft) return new PackageResult(PackageOutcome.InvalidState);

        var missing = await MissingAsync(actorStaffId, package, ct);
        if (missing.Count > 0) return new PackageResult(PackageOutcome.Incomplete, Missing: missing);

        package.Publish();
        await _repo.SaveAsync(package, PackageAuditEntry.Record(package, "PUBLISHED", actorStaffId, _time.GetUtcNow()), ct);
        return new PackageResult(PackageOutcome.Ok, package);
    }

    public async Task<PackageResult> RetireAsync(Guid actorStaffId, Guid id, CancellationToken ct = default)
    {
        var package = await _repo.FindAsync(id, ct);
        if (package is null) return new PackageResult(PackageOutcome.NotFound);
        if (package.Status != PackageStatus.Published) return new PackageResult(PackageOutcome.InvalidState);

        package.Retire();
        await _repo.SaveAsync(package, PackageAuditEntry.Record(package, "RETIRED", actorStaffId, _time.GetUtcNow()), ct);
        return new PackageResult(PackageOutcome.Ok, package);
    }

    /// <summary>Saves an edit; a published package must stay complete, otherwise the edit is refused and nothing is saved.</summary>
    private async Task<PackageResult> SaveEditedAsync(Guid actor, Package package, string action, CancellationToken ct)
    {
        if (package.Status == PackageStatus.Published)
        {
            var missing = await MissingAsync(actor, package, ct);
            if (missing.Count > 0) return new PackageResult(PackageOutcome.Incomplete, Missing: missing);
        }
        await _repo.SaveAsync(package, PackageAuditEntry.Record(package, action, actor, _time.GetUtcNow()), ct);
        return new PackageResult(PackageOutcome.Ok, package);
    }

    private async Task<IReadOnlyList<string>> MissingAsync(Guid actor, Package package, CancellationToken ct)
    {
        var tiers = await _tiers.ListTiersAsync(actor, ct);
        var window = package.SeasonWindowId is { } wid ? await FindSeasonAsync(wid, ct) : null;
        return package.MissingForPublish(tiers, window);
    }

    private async Task<Domain.AdminCatalog.Season?> FindSeasonAsync(Guid id, CancellationToken ct) => await _seasons.FindAsync(id, ct);

    private async Task<Dictionary<string, string>> ValidateBasicsAsync(PackageInput input, CancellationToken ct)
    {
        var errors = new Dictionary<string, string>(Package.Validate(input.Name, input.Collection, input.DefaultRooms, input.MaxRooms,
            input.Description, input.ImageUrl, input.ImageAlt));
        if (input.SeasonWindowId is { } wid && await FindSeasonAsync(wid, ct) is null) errors["seasonWindowId"] = "Season window not found.";
        return errors;
    }

    private async Task CheckReferencesAsync(Guid actor, PackagePartKind kind, IReadOnlyList<ScopeDraft> scopes, Dictionary<string, string> errors, CancellationToken ct)
    {
        var tierIds = (await _tiers.ListTiersAsync(actor, ct)).Select(t => t.Id).ToHashSet();
        var areaKind = kind == PackagePartKind.Interior ? AreaKind.Interior : AreaKind.Exterior;
        var itemCache = new Dictionary<Guid, CatalogItem?>();
        for (var i = 0; i < scopes.Count; i++)
        {
            var s = scopes[i];
            var room = await _catalogConfig.FindRoomTypeAsync(s.RefId, areaKind, ct);
            if (room is null) errors[$"scopes[{i}].refId"] = kind == PackagePartKind.Interior ? "Room type not found." : "Area not found.";
            else if (!room.Active) errors[$"scopes[{i}].refId"] = kind == PackagePartKind.Interior ? "Room type is inactive." : "Area is inactive.";
            for (var j = 0; j < s.Items.Count; j++)
            {
                var itemId = s.Items[j].CatalogItemId;
                if (!itemCache.TryGetValue(itemId, out var item)) itemCache[itemId] = item = await _items.FindAsync(itemId, ct);
                if (item is null) errors[$"scopes[{i}].items[{j}].catalogItemId"] = "Catalog item not found.";
                else if (!item.Active) errors[$"scopes[{i}].items[{j}].catalogItemId"] = "Catalog item is retired.";
                for (var k = 0; k < s.Items[j].PerTier.Count; k++)
                    if (!tierIds.Contains(s.Items[j].PerTier[k].TierId)) errors[$"scopes[{i}].items[{j}].perTier[{k}].tierId"] = "Tier not found.";
            }
        }
    }
}
