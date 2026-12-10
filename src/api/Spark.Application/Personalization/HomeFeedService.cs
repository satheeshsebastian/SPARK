using Spark.Application.Catalog;
using Spark.Application.Customers;
using Spark.Application.Loyalty;
using Spark.Domain.Catalog;
using Spark.Domain.Personalization;

namespace Spark.Application.Personalization;

/// <summary>Persistence port for <see cref="HomeFeedVisit"/>.</summary>
public interface IHomeFeedRepository
{
    /// <summary>Finds the visit record of the account.</summary>
    Task<HomeFeedVisit?> FindVisitAsync(Guid accountId, CancellationToken ct = default);

    /// <summary>Inserts or updates the visit record.</summary>
    Task SaveVisitAsync(HomeFeedVisit visit, CancellationToken ct = default);
}

/// <summary>Personalized home and full catalog browse (UC-004, AC-104, AC-105).</summary>
public interface IHomeFeedService
{
    /// <summary>
    /// Builds the home feed: packages matching the stated interests (or all published packages for <see cref="HomeFeedScope.All"/>),
    /// the rewards the balance covers and the balance. Records the visit.
    /// </summary>
    Task<HomeFeed> GetAsync(Guid accountId, HomeFeedScope scope, CancellationToken ct = default);
}

/// <inheritdoc cref="IHomeFeedService"/>
public sealed class HomeFeedService : IHomeFeedService, IApplicationService
{
    private readonly IPreferenceService _preferences;
    private readonly IPackageCatalogService _catalog;
    private readonly ILoyaltyLedgerService _loyalty;
    private readonly IHomeFeedRepository _repo;
    private readonly TimeProvider _time;

    /// <summary>Creates the service.</summary>
    public HomeFeedService(IPreferenceService preferences, IPackageCatalogService catalog, ILoyaltyLedgerService loyalty,
        IHomeFeedRepository repo, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(loyalty);
        ArgumentNullException.ThrowIfNull(repo);
        _preferences = preferences;
        _catalog = catalog;
        _loyalty = loyalty;
        _repo = repo;
        _time = time ?? TimeProvider.System;
    }

    /// <inheritdoc />
    public async Task<HomeFeed> GetAsync(Guid accountId, HomeFeedScope scope, CancellationToken ct = default)
    {
        var p = await _preferences.GetAsync(accountId, ct);
        var interests = new HomeFeedInterests(p.RoomTypes, p.Styles, p.Colors);
        var summary = await _loyalty.GetSummaryAsync(accountId, ct);
        var offers = HomeFeedRules.EligibleOffers(_loyalty.Rewards().Select(r => (r.Id, r.Name, r.Points, r.ValueMinor)), summary.Balance);

        var all = await _catalog.ListAsync(new PackageCatalogFilter(), ct);
        var packages = scope == HomeFeedScope.All ? all : all.Where(e => HomeFeedRules.Matches(interests, e)).ToList();

        var now = _time.GetUtcNow();
        var visit = await _repo.FindVisitAsync(accountId, ct);
        var newUser = visit is null && interests.IsEmpty;
        if (visit is null) visit = HomeFeedVisit.Create(accountId, now);
        else visit.Touch(now);
        await _repo.SaveVisitAsync(visit, ct);

        return new HomeFeed(newUser, scope, interests, summary.Balance, offers, packages);
    }
}
