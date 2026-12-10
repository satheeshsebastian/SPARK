using Spark.Domain.Catalog;

namespace Spark.Domain.Personalization;

/// <summary>Which packages the home feed lists: those matching the customer's stated interests, or every published package (AC-105).</summary>
public enum HomeFeedScope { Matched = 0, All = 1 }

/// <summary>The customer's stated interests (decorating preferences) used to pick packages.</summary>
public sealed record HomeFeedInterests(IReadOnlyList<string> RoomTypes, IReadOnlyList<string> Styles, IReadOnlyList<string> Colors)
{
    /// <summary>True when nothing was stated.</summary>
    public bool IsEmpty => RoomTypes.Count == 0 && Styles.Count == 0 && Colors.Count == 0;
}

/// <summary>A loyalty reward the customer can redeem now with the current balance.</summary>
public sealed record HomeFeedOffer(string Id, string Name, int Points, long ValueMinor);

/// <summary>The personalized home read model (contract catalog v1, <c>GET /me/home-feed</c>).</summary>
public sealed record HomeFeed(
    bool NewUser, HomeFeedScope Scope, HomeFeedInterests Interests, int Balance,
    IReadOnlyList<HomeFeedOffer> Offers, IReadOnlyList<PackageCatalogEntry> Packages);

/// <summary>Records that a customer has opened the home page, so a first-time customer can be told apart from a returning one.</summary>
public sealed class HomeFeedVisit
{
    private HomeFeedVisit() { }

    /// <summary>Owning account (primary key).</summary>
    public Guid AccountId { get; private set; }

    /// <summary>First time the home feed was loaded.</summary>
    public DateTimeOffset FirstVisitAt { get; private set; }

    /// <summary>Latest time the home feed was loaded.</summary>
    public DateTimeOffset LastVisitAt { get; private set; }

    /// <summary>Number of times the home feed was loaded.</summary>
    public int Visits { get; private set; }

    /// <summary>First visit.</summary>
    public static HomeFeedVisit Create(Guid accountId, DateTimeOffset now) =>
        new() { AccountId = accountId, FirstVisitAt = now, LastVisitAt = now, Visits = 1 };

    /// <summary>Another visit.</summary>
    public void Touch(DateTimeOffset now)
    {
        LastVisitAt = now;
        Visits++;
    }
}

/// <summary>Pure matching rules for the personalized feed.</summary>
public static class HomeFeedRules
{
    /// <summary>
    /// A package matches when any stated style or color appears in its name, summary or collection, or any stated room type
    /// is one of its interior rooms or exterior areas (case-insensitive).
    /// </summary>
    public static bool Matches(HomeFeedInterests interests, PackageCatalogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(interests);
        ArgumentNullException.ThrowIfNull(entry);
        var text = $"{entry.Name} {entry.Summary} {entry.Collection}";
        bool InText(string v) => text.Contains(v, StringComparison.OrdinalIgnoreCase);
        bool Named(string v) => entry.RoomTypes.Concat(entry.ExteriorAreas).Any(n => string.Equals(n, v, StringComparison.OrdinalIgnoreCase));
        return interests.Styles.Any(InText) || interests.Colors.Any(InText) || interests.RoomTypes.Any(Named);
    }

    /// <summary>Rewards the balance covers, cheapest first.</summary>
    public static IReadOnlyList<HomeFeedOffer> EligibleOffers(IEnumerable<(string Id, string Name, int Points, long ValueMinor)> rewards, int balance) =>
        rewards.Where(r => r.Points <= balance).OrderBy(r => r.Points).ThenBy(r => r.Id, StringComparer.Ordinal)
            .Select(r => new HomeFeedOffer(r.Id, r.Name, r.Points, r.ValueMinor)).ToList();
}
