using Spark.Domain.Catalog;

namespace Spark.Application.Catalog;

public sealed record CatalogItemInput(
    string? Sku, string? Name, string? Category, string? Unit, string? Description, string? ImageUrl, string? ImageAlt, bool? Active = null);

public sealed record PackageRef(Guid Id, string Name);

public enum CatalogItemOutcome { Ok, Invalid, SkuExists, ItemInUse, NotFound }

public sealed record CatalogItemResult(
    CatalogItemOutcome Outcome,
    CatalogItem? Item = null,
    IReadOnlyDictionary<string, string>? Errors = null,
    IReadOnlyList<PackageRef>? Packages = null);

public interface ICatalogItemRepository
{
    Task<IReadOnlyList<CatalogItem>> ListAsync(CancellationToken ct = default);
    Task<CatalogItem?> FindAsync(Guid id, CancellationToken ct = default);
    Task<bool> SkuExistsAsync(string normalizedSku, Guid? exceptId, CancellationToken ct = default);
    /// <summary>Saves the new item, its version snapshot and its audit entry in one unit of work.</summary>
    Task AddAsync(CatalogItem item, CatalogItemVersion version, CatalogItemAuditEntry audit, CancellationToken ct = default);
    Task SaveAsync(CatalogItem item, CatalogItemVersion version, CatalogItemAuditEntry audit, CancellationToken ct = default);
    /// <summary>PUBLISHED packages that use the item (empty until the package catalog, US-008, exists).</summary>
    Task<IReadOnlyList<PackageRef>> PublishedPackagesUsingAsync(Guid itemId, CancellationToken ct = default);
}

public interface ICatalogItemService
{
    Task<IReadOnlyList<CatalogItem>> ListAsync(CancellationToken ct = default);
    Task<CatalogItem?> GetAsync(Guid id, CancellationToken ct = default);
    Task<CatalogItemResult> CreateAsync(Guid actorStaffId, CatalogItemInput input, CancellationToken ct = default);
    Task<CatalogItemResult> UpdateAsync(Guid actorStaffId, Guid id, CatalogItemInput input, CancellationToken ct = default);
}

/// <summary>Catalog items (UC-030; AC-014..AC-016). Authorization is done by the caller via the US-003 staff guard.</summary>
public sealed class CatalogItemService : ICatalogItemService, IApplicationService
{
    private readonly ICatalogItemRepository _repo;
    private readonly TimeProvider _time;

    public CatalogItemService(ICatalogItemRepository repo, TimeProvider? time = null)
    {
        _repo = repo;
        _time = time ?? TimeProvider.System;
    }

    public Task<IReadOnlyList<CatalogItem>> ListAsync(CancellationToken ct = default) => _repo.ListAsync(ct);

    public Task<CatalogItem?> GetAsync(Guid id, CancellationToken ct = default) => _repo.FindAsync(id, ct);

    public async Task<CatalogItemResult> CreateAsync(Guid actorStaffId, CatalogItemInput input, CancellationToken ct = default)
    {
        var errors = CatalogItem.Validate(input.Sku, input.Name, input.Category, input.Unit, input.Description, input.ImageUrl, input.ImageAlt);
        if (errors.Count > 0) return new CatalogItemResult(CatalogItemOutcome.Invalid, Errors: errors);
        if (await _repo.SkuExistsAsync(CatalogItem.NormalizeSku(input.Sku), null, ct)) return new CatalogItemResult(CatalogItemOutcome.SkuExists);

        var item = CatalogItem.Create(input.Sku!, input.Name!, input.Category!, input.Unit!, input.Description, input.ImageUrl, input.ImageAlt);
        var now = _time.GetUtcNow();
        await _repo.AddAsync(item, CatalogItemVersion.Snapshot(item, now), CatalogItemAuditEntry.Record(item, "CREATED", actorStaffId, now), ct);
        return new CatalogItemResult(CatalogItemOutcome.Ok, item);
    }

    public async Task<CatalogItemResult> UpdateAsync(Guid actorStaffId, Guid id, CatalogItemInput input, CancellationToken ct = default)
    {
        var item = await _repo.FindAsync(id, ct);
        if (item is null) return new CatalogItemResult(CatalogItemOutcome.NotFound);
        var errors = CatalogItem.Validate(input.Sku, input.Name, input.Category, input.Unit, input.Description, input.ImageUrl, input.ImageAlt);
        if (errors.Count > 0) return new CatalogItemResult(CatalogItemOutcome.Invalid, Errors: errors);
        if (await _repo.SkuExistsAsync(CatalogItem.NormalizeSku(input.Sku), id, ct)) return new CatalogItemResult(CatalogItemOutcome.SkuExists);

        var active = input.Active ?? item.Active;
        var retiring = item.Active && !active;
        if (retiring)
        {
            var packages = await _repo.PublishedPackagesUsingAsync(id, ct);
            if (packages.Count > 0) return new CatalogItemResult(CatalogItemOutcome.ItemInUse, Packages: packages);
        }

        item.Update(input.Sku!, input.Name!, input.Category!, input.Unit!, input.Description, input.ImageUrl, input.ImageAlt, active);
        var now = _time.GetUtcNow();
        var action = retiring ? "RETIRED" : !item.Active ? "UPDATED_INACTIVE" : "UPDATED";
        await _repo.SaveAsync(item, CatalogItemVersion.Snapshot(item, now), CatalogItemAuditEntry.Record(item, action, actorStaffId, now), ct);
        return new CatalogItemResult(CatalogItemOutcome.Ok, item);
    }
}
