using Spark.Domain.Customers;

namespace Spark.Application.Customers;

/// <summary>Contract identity v1 <c>/me/preferences</c> body and response.</summary>
public sealed record PreferencesDto(IReadOnlyList<string> RoomTypes, IReadOnlyList<string> Styles, IReadOnlyList<string> Colors, string? SpecialRequests);

/// <summary>Request body for saving preferences; lists may be null (treated as none selected).</summary>
public sealed record PreferencesRequest(IReadOnlyList<string>? RoomTypes, IReadOnlyList<string>? Styles, IReadOnlyList<string>? Colors, string? SpecialRequests);

/// <summary>Decorating preferences use cases (UC-002, AC-010).</summary>
public interface IPreferenceService
{
    /// <summary>Returns the saved preferences, or empty ones when none were saved yet.</summary>
    Task<PreferencesDto> GetAsync(Guid accountId, CancellationToken ct = default);

    /// <summary>Validates and saves (create or replace) the account's preferences.</summary>
    Task<CustomerResult<PreferencesDto>> SaveAsync(Guid accountId, PreferencesRequest request, CancellationToken ct = default);
}

/// <summary>Persistence port for <see cref="Preference"/>.</summary>
public interface IPreferenceRepository
{
    /// <summary>Finds the preferences owned by the account.</summary>
    Task<Preference?> FindAsync(Guid accountId, CancellationToken ct = default);

    /// <summary>Inserts or updates the preferences.</summary>
    Task SaveAsync(Preference preference, CancellationToken ct = default);
}

/// <inheritdoc cref="IPreferenceService"/>
public sealed class PreferenceService : IPreferenceService, IApplicationService
{
    /// <summary>Maximum length of the special requests text.</summary>
    public const int MaxSpecialRequests = 500;

    /// <summary>Allowed room types.</summary>
    public static readonly IReadOnlyList<string> RoomTypes =
        ["Entryway", "Living room", "Dining room", "Kitchen", "Bedroom", "Porch", "Yard"];

    /// <summary>Allowed favorite styles.</summary>
    public static readonly IReadOnlyList<string> Styles = ["Classic", "Cottage", "Modern", "Rustic", "Coastal", "Minimal"];

    /// <summary>Allowed favorite colors.</summary>
    public static readonly IReadOnlyList<string> Colors = ["Red and gold", "Sage and blush", "White and silver", "Burnt orange", "Teal"];

    private readonly IPreferenceRepository _repo;
    private readonly TimeProvider _time;

    /// <summary>Creates the service.</summary>
    public PreferenceService(IPreferenceRepository repo, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(repo);
        _repo = repo;
        _time = time ?? TimeProvider.System;
    }

    /// <inheritdoc />
    public async Task<PreferencesDto> GetAsync(Guid accountId, CancellationToken ct = default)
    {
        var p = await _repo.FindAsync(accountId, ct);
        return p is null ? new PreferencesDto([], [], [], null) : ToDto(p);
    }

    /// <inheritdoc />
    public async Task<CustomerResult<PreferencesDto>> SaveAsync(Guid accountId, PreferencesRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var errors = new Dictionary<string, string>();
        var rooms = Pick(request.RoomTypes, RoomTypes, "roomTypes", "Choose rooms from the list.", errors);
        var styles = Pick(request.Styles, Styles, "styles", "Choose styles from the list.", errors);
        var colors = Pick(request.Colors, Colors, "colors", "Choose colors from the list.", errors);
        var special = request.SpecialRequests?.Trim();
        if (special is { Length: > MaxSpecialRequests })
            errors["specialRequests"] = $"Use {MaxSpecialRequests} characters or fewer.";
        if (errors.Count > 0) return CustomerResult<PreferencesDto>.Invalid(errors);

        var now = _time.GetUtcNow();
        var existing = await _repo.FindAsync(accountId, ct);
        if (existing is null) existing = Preference.Create(accountId, rooms, styles, colors, special, now);
        else existing.Apply(rooms, styles, colors, special, now);
        await _repo.SaveAsync(existing, ct);
        return CustomerResult<PreferencesDto>.Ok(ToDto(existing));
    }

    private static List<string> Pick(IReadOnlyList<string>? chosen, IReadOnlyList<string> allowed, string field, string message,
        Dictionary<string, string> errors)
    {
        var result = new List<string>();
        foreach (var raw in chosen ?? [])
        {
            var match = allowed.FirstOrDefault(a => string.Equals(a, raw?.Trim(), StringComparison.OrdinalIgnoreCase));
            if (match is null) { errors[field] = message; return result; }
            if (!result.Contains(match)) result.Add(match);
        }
        return result;
    }

    private static PreferencesDto ToDto(Preference p) =>
        new(Preference.Split(p.RoomTypes), Preference.Split(p.Styles), Preference.Split(p.Colors), p.SpecialRequests);
}
