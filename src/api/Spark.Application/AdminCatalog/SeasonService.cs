using Spark.Domain.AdminCatalog;

namespace Spark.Application.AdminCatalog;

public sealed record SeasonInput(
    string? Collection, int? Year, DateOnly? BookingOpens, DateOnly? BookingCloses, DateOnly? ServiceStart, DateOnly? ServiceEnd);

public enum SeasonOutcome { Ok, Invalid, Duplicate, NotFound }

public sealed record SeasonResult(SeasonOutcome Outcome, Season? Season = null, IReadOnlyDictionary<string, string>? Errors = null);

/// <summary>A season with its storefront availability on the day it was computed.</summary>
public sealed record SeasonAvailabilityView(Season Season, SeasonAvailability Availability);

public interface ISeasonRepository
{
    Task<IReadOnlyList<Season>> ListAsync(CancellationToken ct = default);
    Task<Season?> FindAsync(Guid id, CancellationToken ct = default);
    Task<bool> ExistsAsync(string collection, int year, Guid? exceptId, CancellationToken ct = default);
    Task AddAsync(Season season, CancellationToken ct = default);
    Task SaveAsync(Season season, CancellationToken ct = default);
}

public interface ISeasonService
{
    Task<IReadOnlyList<Season>> ListAsync(CancellationToken ct = default);
    Task<SeasonResult> CreateAsync(SeasonInput input, CancellationToken ct = default);
    Task<SeasonResult> UpdateAsync(Guid id, SeasonInput input, CancellationToken ct = default);
    /// <summary>Storefront view: every season with Upcoming/Open/Closed computed from its booking window and today's date (UTC).</summary>
    Task<IReadOnlyList<SeasonAvailabilityView>> StorefrontAsync(CancellationToken ct = default);
}

/// <summary>Seasons and booking windows (UC-017; AC-027). Authorization is done by the caller via the US-003 staff guard.</summary>
public sealed class SeasonService : ISeasonService, IApplicationService
{
    private readonly ISeasonRepository _repo;
    private readonly TimeProvider _time;

    public SeasonService(ISeasonRepository repo, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(repo);
        _repo = repo;
        _time = time ?? TimeProvider.System;
    }

    public async Task<IReadOnlyList<Season>> ListAsync(CancellationToken ct = default) => Sort(await _repo.ListAsync(ct));

    public async Task<SeasonResult> CreateAsync(SeasonInput input, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var errors = Check(input);
        if (errors.Count > 0) return new SeasonResult(SeasonOutcome.Invalid, Errors: errors);
        if (await _repo.ExistsAsync(input.Collection!, input.Year!.Value, null, ct)) return new SeasonResult(SeasonOutcome.Duplicate);

        var season = Season.Create(input.Collection!, input.Year.Value, input.BookingOpens!.Value, input.BookingCloses!.Value,
            input.ServiceStart!.Value, input.ServiceEnd!.Value);
        await _repo.AddAsync(season, ct);
        return new SeasonResult(SeasonOutcome.Ok, season);
    }

    public async Task<SeasonResult> UpdateAsync(Guid id, SeasonInput input, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var season = await _repo.FindAsync(id, ct);
        if (season is null) return new SeasonResult(SeasonOutcome.NotFound);
        var errors = Check(input);
        if (errors.Count > 0) return new SeasonResult(SeasonOutcome.Invalid, Errors: errors);
        if (await _repo.ExistsAsync(input.Collection!, input.Year!.Value, id, ct)) return new SeasonResult(SeasonOutcome.Duplicate);

        season.Update(input.Collection!, input.Year.Value, input.BookingOpens!.Value, input.BookingCloses!.Value,
            input.ServiceStart!.Value, input.ServiceEnd!.Value);
        await _repo.SaveAsync(season, ct);
        return new SeasonResult(SeasonOutcome.Ok, season);
    }

    public async Task<IReadOnlyList<SeasonAvailabilityView>> StorefrontAsync(CancellationToken ct = default)
    {
        var today = DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime);
        return Sort(await _repo.ListAsync(ct)).Select(s => new SeasonAvailabilityView(s, s.AvailabilityOn(today))).ToList();
    }

    private static IReadOnlyDictionary<string, string> Check(SeasonInput i) =>
        Season.Validate(i.Collection, i.Year, i.BookingOpens, i.BookingCloses, i.ServiceStart, i.ServiceEnd);

    private static IReadOnlyList<Season> Sort(IEnumerable<Season> seasons) =>
        seasons.OrderBy(s => s.BookingOpens).ThenBy(s => s.Collection, StringComparer.Ordinal).ToList();
}
