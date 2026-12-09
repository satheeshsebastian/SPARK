using Spark.Application.Authorization;
using Spark.Domain.Authorization;
using Spark.Domain.Locations;

namespace Spark.Application.Locations;

public sealed record LocationInput(string? Name, string? TimeZone, IReadOnlyList<string>? PostalCodes, int? DefaultCapacity, bool? Active = null);

public enum LocationOutcome { Ok, Invalid, AreaOverlap, NotFound }

public sealed record LocationResult(
    LocationOutcome Outcome,
    Location? Location = null,
    IReadOnlyDictionary<string, string>? Errors = null,
    string? OverlapPostalCode = null,
    string? OverlapLocationName = null);

public sealed record ServiceAreaResult(bool Serviceable, Guid? LocationId, string? LocationName);

public interface ILocationRepository
{
    Task<IReadOnlyList<Location>> ListAsync(CancellationToken ct = default);
    Task<Location?> FindAsync(Guid id, CancellationToken ct = default);
    Task AddAsync(Location location, CancellationToken ct = default);
    Task SaveAsync(Location location, CancellationToken ct = default);
}

public interface ILocationService
{
    Task<IReadOnlyList<Location>> ListAllAsync(CancellationToken ct = default);
    /// <summary>Locations visible to staff: all for a Central Admin (ViewAllLocations), otherwise only assigned ones.</summary>
    Task<IReadOnlyList<Location>> ListForAsync(StaffPrincipal principal, CancellationToken ct = default);
    /// <summary>Single location with location-scope enforcement; null = not found or out of scope (no data leak).</summary>
    Task<Location?> GetForAsync(StaffPrincipal principal, Guid id, CancellationToken ct = default);
    Task<LocationResult> CreateAsync(LocationInput input, CancellationToken ct = default);
    Task<LocationResult> UpdateAsync(Guid id, LocationInput input, CancellationToken ct = default);
    /// <summary>Availability hook: is this ZIP served by an ACTIVE location? Inactive locations are never serviceable (AC-013).</summary>
    Task<ServiceAreaResult> CheckServiceAreaAsync(string? postalCode, CancellationToken ct = default);
}

/// <summary>Locations and service areas (UC-025; AC-011..AC-013). Role checks are done by the caller via the US-003 staff guard.</summary>
public sealed class LocationService(ILocationRepository repo, IStaffRoleService staff) : ILocationService, IApplicationService
{
    public Task<IReadOnlyList<Location>> ListAllAsync(CancellationToken ct = default) => repo.ListAsync(ct);

    public async Task<IReadOnlyList<Location>> ListForAsync(StaffPrincipal principal, CancellationToken ct = default)
    {
        var all = await repo.ListAsync(ct);
        return all.Where(l => InScope(principal, l.Id)).ToList();
    }

    public async Task<Location?> GetForAsync(StaffPrincipal principal, Guid id, CancellationToken ct = default)
    {
        if (!InScope(principal, id)) return null;
        return await repo.FindAsync(id, ct);
    }

    private bool InScope(StaffPrincipal p, Guid id) =>
        staff.Authorize(p, [StaffPermission.StaffAccess], id.ToString()) == AccessDecision.Allowed;

    public async Task<LocationResult> CreateAsync(LocationInput input, CancellationToken ct = default)
    {
        var parsed = Validate(input, out var codes);
        if (parsed is not null) return parsed;

        var overlap = await FindOverlapAsync(codes, null, ct);
        if (overlap is not null) return overlap;

        var location = Location.Create(input.Name!, input.TimeZone!, codes, input.DefaultCapacity!.Value);
        if (input.Active == false) location.Update(location.Name, location.TimeZone, codes, location.DefaultCapacity, false);
        await repo.AddAsync(location, ct);
        return new LocationResult(LocationOutcome.Ok, location);
    }

    public async Task<LocationResult> UpdateAsync(Guid id, LocationInput input, CancellationToken ct = default)
    {
        var location = await repo.FindAsync(id, ct);
        if (location is null) return new LocationResult(LocationOutcome.NotFound);
        var invalid = Validate(input, out var codes);
        if (invalid is not null) return invalid;

        var active = input.Active ?? location.Active;
        // Only an active location owns its ZIPs, so only an active result can overlap (reactivation is checked too).
        if (active)
        {
            var overlap = await FindOverlapAsync(codes, id, ct);
            if (overlap is not null) return overlap;
        }
        // Deactivation only flips the flag: confirmed orders live in other aggregates and are untouched (AC-013).
        location.Update(input.Name!, input.TimeZone!, codes, input.DefaultCapacity!.Value, active);
        await repo.SaveAsync(location, ct);
        return new LocationResult(LocationOutcome.Ok, location);
    }

    public async Task<ServiceAreaResult> CheckServiceAreaAsync(string? postalCode, CancellationToken ct = default)
    {
        var zip = postalCode?.Trim();
        if (zip is null || zip.Length != 5 || !zip.All(char.IsAsciiDigit)) return new ServiceAreaResult(false, null, null);
        var owner = (await repo.ListAsync(ct)).FirstOrDefault(l => l.Serves(zip));
        return owner is null ? new ServiceAreaResult(false, null, null) : new ServiceAreaResult(true, owner.Id, owner.Name);
    }

    private static LocationResult? Validate(LocationInput input, out IReadOnlyList<string> codes)
    {
        var (parsed, zipErrors) = Location.ParsePostalCodes(input.PostalCodes);
        codes = parsed;
        var errors = new Dictionary<string, string>(Location.Validate(input.Name, input.TimeZone, parsed, input.DefaultCapacity));
        if (zipErrors.Count > 0) errors["postalCodes"] = string.Join(" ", zipErrors);
        return errors.Count == 0 ? null : new LocationResult(LocationOutcome.Invalid, Errors: errors);
    }

    private async Task<LocationResult?> FindOverlapAsync(IReadOnlyList<string> codes, Guid? exceptId, CancellationToken ct)
    {
        var active = (await repo.ListAsync(ct)).Where(l => l.Active && l.Id != exceptId);
        foreach (var other in active)
        {
            var zip = codes.FirstOrDefault(c => other.PostalCodes.Contains(c));
            if (zip is not null) return new LocationResult(LocationOutcome.AreaOverlap, OverlapPostalCode: zip, OverlapLocationName: other.Name);
        }
        return null;
    }
}
