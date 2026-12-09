using Spark.Application.AdminCatalog;
using Spark.Application.Catalog;
using Spark.Application.Customers;
using Spark.Application.Packages;
using Spark.Application.Pricing;
using Spark.Domain.AdminCatalog;
using Spark.Domain.Cart;
using Spark.Domain.Catalog;
using Spark.Domain.Packages;
using Spark.Domain.Plans;
using Spark.Domain.Pricing;

namespace Spark.Application.Cart;

/// <summary>What the customer chose for one cart line: the package configuration plus the home or the gift recipient it is for.</summary>
public sealed record CartLineSpec(
    Guid? PackageId, string? Scope, Guid? TierId, int? Rooms, IReadOnlyList<Guid>? RoomTypes, IReadOnlyList<Guid>? Areas,
    IReadOnlyList<QuoteAddOnRequest>? AddOns, Guid? HomeId, string? RecipientName);

public sealed record CartNamed(Guid Id, string Name);

public sealed record CartAddOnView(Guid AddOnId, string Name, int Qty);

/// <summary>A cart line as shown: the configuration (AC-060), its price in minor units and whether it can still be bought (AC-061).</summary>
public sealed record CartLineView(
    Guid Id, Guid PackageId, string PackageName, string Season, int Year, string Scope, IReadOnlyList<string> Parts,
    Guid? TierId, string Tier, int? Rooms, IReadOnlyList<CartNamed> RoomTypes, IReadOnlyList<CartNamed> Areas,
    IReadOnlyList<CartAddOnView> AddOns, Guid? HomeId, string? HomeLabel, string? Recipient,
    long PriceMinor, bool Available, string? UnavailableCode, string? UnavailableMessage, string? ReplacementHint);

/// <summary>A group of lines (by home or by recipient) with its subtotal of available lines (AC-058).</summary>
public sealed record CartGroupView(string Key, string Kind, string Label, long SubtotalMinor, IReadOnlyList<CartLineView> Lines);

/// <summary>The whole cart with discounts applied by the shared engine; unavailable lines are excluded from every total (AC-059, AC-061).</summary>
public sealed record CartView(
    string GroupBy, IReadOnlyList<CartGroupView> Groups, int LineCount, int UnavailableCount, long SubtotalMinor,
    IReadOnlyList<AppliedDiscount> Discounts, long DiscountTotalMinor, decimal CapPct, long CapMinor, bool CapApplied, long TotalDueMinor);

public enum CartOutcome { Ok, Invalid, NotFound, Rejected }

/// <summary>Result of reading or changing the cart; <c>LineId</c> is set after an add or an edit.</summary>
public sealed record CartResult(
    CartOutcome Outcome, CartView? Cart = null, Guid? LineId = null, IReadOnlyDictionary<string, string>? Errors = null,
    string? Code = null, string? Message = null);

public interface ICartRepository
{
    Task<IReadOnlyList<CartLine>> ListAsync(Guid accountId, CancellationToken ct = default);
    Task<CartLine?> FindAsync(Guid accountId, Guid lineId, CancellationToken ct = default);
    Task AddAsync(CartLine line, CancellationToken ct = default);
    Task SaveAsync(CartLine line, CancellationToken ct = default);
    Task RemoveAsync(CartLine line, CancellationToken ct = default);
}

public interface ICartService
{
    /// <summary>The cart grouped <c>home</c> (default) or <c>recipient</c> with subtotals, discounts and totals.</summary>
    Task<CartResult> GetAsync(Guid accountId, string? groupBy, CancellationToken ct = default);
    Task<CartResult> AddAsync(Guid accountId, CartLineSpec? spec, string? groupBy = null, CancellationToken ct = default);
    Task<CartResult> UpdateAsync(Guid accountId, Guid lineId, CartLineSpec? spec, string? groupBy = null, CancellationToken ct = default);
    Task<CartResult> RemoveAsync(Guid accountId, Guid lineId, string? groupBy = null, CancellationToken ct = default);
}

/// <summary>
/// The single cart (UC-010; AC-057..AC-061). Lines for different homes, seasons, years and recipients live in one cart; every read
/// re-prices them with the quote calculator (US-014) and the discount engine (US-016), so totals are always current, and lines whose
/// package was retired or whose booking window closed are flagged unavailable and left out of the total.
/// </summary>
public sealed class CartService : ICartService, IApplicationService
{
    public const string GroupByHome = "home";
    public const string GroupByRecipient = "recipient";
    public const string NotAvailable = "PACKAGE_NOT_AVAILABLE";
    public const string OutOfWindow = "PACKAGE_OUT_OF_WINDOW";
    public const string PriceNotValid = "LINE_NOT_VALID";

    private readonly ICartRepository _cart;
    private readonly ICustomerProfileService _profiles;
    private readonly ISeasonService _seasons;
    private readonly IPackageRepository _packages;
    private readonly IQuoteCalculatorService _quotes;
    private readonly IDiscountRuleRepository _rules;
    private readonly ITierRepository _tiers;
    private readonly ICatalogItemRepository _items;
    private readonly TimeProvider _time;

    public CartService(ICartRepository cart, ICustomerProfileService profiles, ISeasonService seasons, IPackageRepository packages,
        IQuoteCalculatorService quotes, IDiscountRuleRepository rules, ITierRepository tiers, ICatalogItemRepository items, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(cart);
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(seasons);
        ArgumentNullException.ThrowIfNull(packages);
        ArgumentNullException.ThrowIfNull(quotes);
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(tiers);
        ArgumentNullException.ThrowIfNull(items);
        _cart = cart;
        _profiles = profiles;
        _seasons = seasons;
        _packages = packages;
        _quotes = quotes;
        _rules = rules;
        _tiers = tiers;
        _items = items;
        _time = time ?? TimeProvider.System;
    }

    public async Task<CartResult> GetAsync(Guid accountId, string? groupBy, CancellationToken ct = default)
    {
        if (ParseGroupBy(groupBy) is not { } by) return BadGroupBy();
        return new CartResult(CartOutcome.Ok, await BuildAsync(accountId, by, ct));
    }

    public async Task<CartResult> AddAsync(Guid accountId, CartLineSpec? spec, string? groupBy = null, CancellationToken ct = default)
    {
        if (ParseGroupBy(groupBy) is not { } by) return BadGroupBy();
        if ((await _cart.ListAsync(accountId, ct)).Count >= CartLine.MaxLinesPerCart)
            return new CartResult(CartOutcome.Rejected, Code: "CART_FULL", Message: $"A cart holds at most {CartLine.MaxLinesPerCart} lines.");
        var v = await ValidateAsync(accountId, spec, ct);
        if (v.Failure is { } f) return f;
        var line = CartLine.Create(accountId, spec!.HomeId, v.HomeLabel, spec.RecipientName, v.Package!.Id, v.Package.Name, v.Season!, v.Year,
            v.Scope!, spec.TierId, spec.Rooms, spec.RoomTypes ?? [], spec.Areas ?? [], AddOnsOf(spec), _time.GetUtcNow());
        await _cart.AddAsync(line, ct);
        return new CartResult(CartOutcome.Ok, await BuildAsync(accountId, by, ct), line.Id);
    }

    public async Task<CartResult> UpdateAsync(Guid accountId, Guid lineId, CartLineSpec? spec, string? groupBy = null, CancellationToken ct = default)
    {
        if (ParseGroupBy(groupBy) is not { } by) return BadGroupBy();
        if (await _cart.FindAsync(accountId, lineId, ct) is not { } line) return NotFound();
        var v = await ValidateAsync(accountId, spec, ct);
        if (v.Failure is { } f) return f;
        line.Apply(spec!.HomeId, v.HomeLabel, spec.RecipientName, v.Package!.Id, v.Package.Name, v.Season!, v.Year, v.Scope!,
            spec.TierId, spec.Rooms, spec.RoomTypes ?? [], spec.Areas ?? [], AddOnsOf(spec));
        await _cart.SaveAsync(line, ct);
        return new CartResult(CartOutcome.Ok, await BuildAsync(accountId, by, ct), line.Id);
    }

    public async Task<CartResult> RemoveAsync(Guid accountId, Guid lineId, string? groupBy = null, CancellationToken ct = default)
    {
        if (ParseGroupBy(groupBy) is not { } by) return BadGroupBy();
        if (await _cart.FindAsync(accountId, lineId, ct) is not { } line) return NotFound();
        await _cart.RemoveAsync(line, ct);
        return new CartResult(CartOutcome.Ok, await BuildAsync(accountId, by, ct), lineId);
    }

    private static string? ParseGroupBy(string? value) => string.IsNullOrWhiteSpace(value) ? GroupByHome : value.Trim().ToLowerInvariant() switch
    {
        GroupByHome => GroupByHome,
        GroupByRecipient => GroupByRecipient,
        _ => null,
    };

    private static CartResult BadGroupBy() =>
        new(CartOutcome.Invalid, Errors: new Dictionary<string, string> { ["groupBy"] = "Group by home or recipient." });

    private static CartResult NotFound() => new(CartOutcome.NotFound, Code: "NOT_FOUND", Message: "We could not find that cart line.");

    private static IReadOnlyList<CartAddOn> AddOnsOf(CartLineSpec spec) =>
        (spec.AddOns ?? []).Where(a => a?.AddOnId is not null && a.Qty is not null).Select(a => new CartAddOn(a.AddOnId!.Value, a.Qty!.Value)).ToList();

    private sealed record Validated(CartResult? Failure, Package? Package, string? Season, int Year, string? Scope, string? HomeLabel);

    /// <summary>Validates a line as the quote calculator would (AC-059): owner, package availability and the configuration itself.</summary>
    private async Task<Validated> ValidateAsync(Guid accountId, CartLineSpec? spec, CancellationToken ct)
    {
        if (spec is null) return Fail(new CartResult(CartOutcome.Invalid, Errors: new Dictionary<string, string> { ["packageId"] = "Choose a package." }));
        var errors = new Dictionary<string, string>(CartLine.ValidateOwner(spec.HomeId, spec.RecipientName));
        if (spec.PackageId is null || spec.PackageId == Guid.Empty) errors["packageId"] = "Choose a package.";
        if (spec.AddOns is not null && spec.AddOns.Any(a => a is null || a.AddOnId is null || a.AddOnId == Guid.Empty || a.Qty is null))
            errors["addOns"] = "Each add-on needs an id and a quantity.";
        if (errors.Count > 0) return Fail(new CartResult(CartOutcome.Invalid, Errors: errors));
        if (PackageSelection.ParseScope(spec.Scope) is not { } scope)
            return Fail(new CartResult(CartOutcome.Rejected, Code: QuoteCalculator.PartRequired, Message: "Choose at least one part: interior, exterior or both."));

        string? homeLabel = null;
        if (spec.HomeId is { } homeId && homeId != Guid.Empty)
        {
            var home = await _profiles.GetHomeAsync(accountId, homeId, ct);
            if (home.Outcome != CustomerOutcome.Ok || home.Value is null)
                return Fail(new CartResult(CartOutcome.NotFound, Code: "HOME_NOT_FOUND", Message: "We could not find that home."));
            homeLabel = HomeName(home.Value);
        }

        var package = await _packages.FindAsync(spec.PackageId!.Value, ct);
        var storefront = await _seasons.StorefrontAsync(ct);
        if (Availability(package, storefront) is { } unavailable)
            return Fail(new CartResult(CartOutcome.Rejected, Code: unavailable.Code, Message: unavailable.Message));
        var window = storefront.First(v => v.Season.Id == package!.SeasonWindowId);

        var quote = await _quotes.QuoteAsync(accountId, new QuoteRequest([ToQuote(spec, spec.PackageId.Value, scope.ToString().ToUpperInvariant())]), ct);
        if (quote.Outcome == QuoteOutcome.Invalid)
            return Fail(new CartResult(CartOutcome.Invalid, Errors: (quote.Errors ?? new Dictionary<string, string>())
                .ToDictionary(e => e.Key.StartsWith("lines[0].", StringComparison.Ordinal) ? e.Key["lines[0].".Length..] : e.Key, e => e.Value)));
        if (quote.Outcome == QuoteOutcome.Rejected)
            return Fail(new CartResult(CartOutcome.Rejected, Code: quote.Code, Message: quote.Message));
        return new Validated(null, package, window.Season.Collection, window.Season.Year, scope.ToString().ToUpperInvariant(), homeLabel);

        static Validated Fail(CartResult r) => new(r, null, null, 0, null, null);
    }

    private static QuoteLineRequest ToQuote(CartLineSpec s, Guid packageId, string scope) =>
        new(packageId, scope, s.TierId, s.Rooms, s.RoomTypes ?? [], s.Areas ?? [], s.AddOns ?? []);

    private static QuoteLineRequest ToQuote(CartLine l) =>
        new(l.PackageId, l.Scope, l.TierId, l.Rooms, l.RoomTypes, l.Areas, l.AddOns.Select(a => new QuoteAddOnRequest(a.AddOnId, a.Qty)).ToList());

    private static string HomeName(HomeDto h) =>
        !string.IsNullOrWhiteSpace(h.Nickname) ? h.Nickname! : $"{h.Street}, {h.City} {h.State}";

    private sealed record Unavailable(string Code, string Message);

    /// <summary>A package can be bought only while it is published and inside its own booking window (AC-061).</summary>
    private static Unavailable? Availability(Package? package, IReadOnlyList<SeasonAvailabilityView> storefront)
    {
        if (package is null || !package.IsOrderable)
            return new Unavailable(NotAvailable, "This package is no longer available.");
        var window = package.SeasonWindowId is { } id ? storefront.FirstOrDefault(v => v.Season.Id == id) : null;
        if (window is null || window.Season.Collection != package.Collection)
            return new Unavailable(OutOfWindow, $"{package.Name} has no open booking window.");
        return window.Availability == SeasonAvailability.Open
            ? null
            : new Unavailable(OutOfWindow, $"Booking for {window.Season.Collection} {window.Season.Year} is closed for {package.Name}.");
    }

    private async Task<CartView> BuildAsync(Guid accountId, string groupBy, CancellationToken ct)
    {
        var lines = await _cart.ListAsync(accountId, ct);
        var storefront = await _seasons.StorefrontAsync(ct);
        var tiers = (await _tiers.ListTiersAsync(ct)).OrderBy(t => t.SortOrder).ToList();
        var roomNames = (await _tiers.ListRoomTypesAsync(AreaKind.Interior, ct)).ToDictionary(r => r.Id, r => r.Name);
        var areaNames = (await _tiers.ListRoomTypesAsync(AreaKind.Exterior, ct)).ToDictionary(r => r.Id, r => r.Name);
        var addOnNames = new Dictionary<Guid, string>();
        foreach (var id in lines.SelectMany(l => l.AddOns).Select(a => a.AddOnId).Distinct())
            addOnNames[id] = (await _items.FindAsync(id, ct))?.Name ?? "Add-on";

        var problems = new Dictionary<Guid, Unavailable>();
        var candidates = new List<CartLine>();
        foreach (var line in lines)
        {
            var package = await _packages.FindAsync(line.PackageId, ct);
            if (Availability(package, storefront) is { } u) problems[line.Id] = u;
            else candidates.Add(line);
        }

        var priced = await PriceAsync(accountId, candidates, problems, ct);
        var views = lines.Select(l => ToView(l, priced.GetValueOrDefault(l.Id), problems.GetValueOrDefault(l.Id), tiers, roomNames, areaNames, addOnNames)).ToList();

        var available = views.Where(v => v.Available).ToList();
        var today = DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime);
        var context = new DiscountContext(today, await _rules.PriorOrderCountAsync(accountId, ct),
            available.Select(v => (v.Season, v.Year)).Distinct().Count(), available.Select(v => v.Year).Distinct().Count(),
            available.Where(v => v.HomeId is not null).Select(v => v.HomeId).Distinct().Count());
        var discounts = DiscountEngine.Apply(available.Select(v => new DiscountLine(v.Id.ToString(), v.PriceMinor)).ToList(),
            await _rules.ListAsync(ct), (await _rules.GetCapAsync(ct)).MaxDiscountPct, context);

        return new CartView(groupBy, Group(views, groupBy), views.Count, views.Count - available.Count, discounts.Subtotal,
            discounts.Discounts, discounts.TotalDiscount, discounts.CapPct, discounts.CapMinor, discounts.CapApplied, discounts.TotalDue);
    }

    /// <summary>Prices the available lines in one quote; when that fails, each line alone, and a line that no longer prices is flagged unavailable.</summary>
    private async Task<Dictionary<Guid, QuoteLine>> PriceAsync(Guid accountId, List<CartLine> candidates, Dictionary<Guid, Unavailable> problems, CancellationToken ct)
    {
        var priced = new Dictionary<Guid, QuoteLine>();
        if (candidates.Count == 0) return priced;
        var all = await _quotes.QuoteAsync(accountId, new QuoteRequest(candidates.Select(ToQuote).ToList()), ct);
        if (all.Outcome == QuoteOutcome.Ok && all.Lines is { } lines && lines.Count == candidates.Count)
        {
            for (var i = 0; i < candidates.Count; i++) priced[candidates[i].Id] = lines[i];
            return priced;
        }
        foreach (var line in candidates)
        {
            var one = await _quotes.QuoteAsync(accountId, new QuoteRequest([ToQuote(line)]), ct);
            if (one.Outcome == QuoteOutcome.Ok && one.Lines is { Count: 1 } l) priced[line.Id] = l[0];
            else problems[line.Id] = new Unavailable(PriceNotValid, one.Message ?? "This selection can no longer be priced.");
        }
        return priced;
    }

    private static CartLineView ToView(CartLine l, QuoteLine? price, Unavailable? problem, IReadOnlyList<Tier> tiers,
        IReadOnlyDictionary<Guid, string> roomNames, IReadOnlyDictionary<Guid, string> areaNames, IReadOnlyDictionary<Guid, string> addOnNames)
    {
        var tierId = l.TierId ?? (tiers.Count == 0 ? null : tiers[tiers.Count / 2].Id);
        var tier = price?.Tier ?? tiers.FirstOrDefault(t => t.Id == tierId)?.Name ?? "";
        var parts = new List<string>();
        if (l.Scope is "INTERIOR" or "BOTH") parts.Add("INTERIOR");
        if (l.Scope is "EXTERIOR" or "BOTH") parts.Add("EXTERIOR");
        var available = problem is null && price is not null;
        var rooms = l.Scope is "INTERIOR" or "BOTH" ? l.Rooms ?? price?.Interior?.Rooms : null;
        return new CartLineView(
            l.Id, l.PackageId, l.PackageName, l.Season, l.Year, l.Scope, parts, tierId, tier, rooms,
            l.RoomTypes.Select(id => new CartNamed(id, roomNames.GetValueOrDefault(id, "Room"))).ToList(),
            l.Areas.Select(id => new CartNamed(id, areaNames.GetValueOrDefault(id, "Area"))).ToList(),
            l.AddOns.Select(a => new CartAddOnView(a.AddOnId, addOnNames.GetValueOrDefault(a.AddOnId, "Add-on"), a.Qty)).ToList(),
            l.HomeId, l.HomeLabel, l.RecipientName,
            available ? price!.Subtotal : 0, available, available ? null : problem?.Code ?? PriceNotValid,
            available ? null : problem?.Message ?? "This selection can no longer be priced.",
            available ? null : $"Remove this line or replace it with another {l.Season} package.");
    }

    /// <summary>Groups by home (gift lines without a home go under their recipient) or by recipient (the customer's own lines go under "me").</summary>
    private static List<CartGroupView> Group(IReadOnlyList<CartLineView> lines, string groupBy)
    {
        (string Key, string Kind, string Label) KeyOf(CartLineView l) =>
            groupBy == GroupByHome && l.HomeId is { } h ? ($"home:{h}", "HOME", $"For: {l.HomeLabel ?? "Home"}")
            : l.Recipient is { } r ? ($"recipient:{r.ToLowerInvariant()}", "RECIPIENT", $"Gift for: {r}")
            : ("self", "SELF", "For: me");

        return lines.GroupBy(l => KeyOf(l).Key).Select(g =>
        {
            var k = KeyOf(g.First());
            return new CartGroupView(k.Key, k.Kind, k.Label, g.Where(l => l.Available).Sum(l => l.PriceMinor), g.ToList());
        }).ToList();
    }
}
