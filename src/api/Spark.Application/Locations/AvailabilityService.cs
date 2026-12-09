using Spark.Application.Customers;
using Spark.Domain.Locations;

namespace Spark.Application.Locations;

public sealed record AvailabilityResult(
    bool Serviceable,
    Guid? LocationId,
    string? LocationName,
    string? TimeZone,
    DateOnly? NextBookableDate)
{
    /// <summary>AC-056: package lines for a home can only be checked out when the home is serviceable.</summary>
    public bool CanCheckout => Serviceable;

    public static AvailabilityResult NotServiceable { get; } = new(false, null, null, null, null);
}

public enum AvailabilityOutcome { Ok, NotFound }

public sealed record HomeAvailabilityResult(AvailabilityOutcome Outcome, Guid? HomeId = null, AvailabilityResult? Availability = null);

public interface IAvailabilityRepository
{
    Task<IReadOnlyList<LocationDayCapacity>> ListFromAsync(Guid locationId, DateOnly from, CancellationToken ct = default);
}

public interface IAvailabilityService
{
    Task<AvailabilityResult> CheckPostalCodeAsync(string? postalCode, CancellationToken ct = default);

    /// <summary>Availability of one of the caller's homes; a home of another account is NotFound.</summary>
    Task<HomeAvailabilityResult> CheckHomeAsync(Guid accountId, Guid homeId, CancellationToken ct = default);
}

/// <summary>Service availability by address and serving location (UC-003; AC-055, AC-056). Reuses the US-006 service-area lookup.</summary>
public sealed class AvailabilityService(
    ILocationService locations,
    ILocationRepository locationRepo,
    IAvailabilityRepository capacity,
    ICustomerProfileService profiles,
    TimeProvider? clock = null) : IAvailabilityService, IApplicationService
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public async Task<AvailabilityResult> CheckPostalCodeAsync(string? postalCode, CancellationToken ct = default)
    {
        var area = await locations.CheckServiceAreaAsync(postalCode, ct);
        if (!area.Serviceable || area.LocationId is not { } id) return AvailabilityResult.NotServiceable;

        var location = await locationRepo.FindAsync(id, ct);
        // The service-area lookup only matches active locations; a vanished or deactivated row is treated as not serviceable.
        if (location is null || !location.Active) return AvailabilityResult.NotServiceable;

        var today = Availability.TodayAt(location.TimeZone, _clock.GetUtcNow());
        var overrides = await capacity.ListFromAsync(id, today, ct);
        var next = Availability.NextBookableDate(location.DefaultCapacity, overrides, today);
        return new AvailabilityResult(true, location.Id, location.Name, location.TimeZone, next);
    }

    public async Task<HomeAvailabilityResult> CheckHomeAsync(Guid accountId, Guid homeId, CancellationToken ct = default)
    {
        var home = await profiles.GetHomeAsync(accountId, homeId, ct);
        if (home.Outcome != CustomerOutcome.Ok || home.Value is null) return new HomeAvailabilityResult(AvailabilityOutcome.NotFound);
        return new HomeAvailabilityResult(AvailabilityOutcome.Ok, homeId, await CheckPostalCodeAsync(home.Value.Zip, ct));
    }
}
