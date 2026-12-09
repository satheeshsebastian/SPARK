using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Spark.Application.Catalog;
using Spark.Application.Packages;
using Spark.Domain.Catalog;
using Spark.Domain.Plans;
using Spark.Domain.Pricing;

namespace Spark.Application.Pricing;

/// <summary>One requested add-on of a line.</summary>
public sealed record QuoteAddOnRequest(Guid? AddOnId, int? Qty);

/// <summary>One line to price; <c>Scope</c> is INTERIOR, EXTERIOR or BOTH. A missing tier means the middle tier, missing rooms mean the package default N.</summary>
public sealed record QuoteLineRequest(
    Guid? PackageId, string? Scope, Guid? TierId, int? Rooms,
    IReadOnlyList<Guid>? RoomTypes, IReadOnlyList<Guid>? Areas, IReadOnlyList<QuoteAddOnRequest>? AddOns);

/// <summary>A quote request. Prices are always taken at server time; the client cannot choose the pricing date.</summary>
public sealed record QuoteRequest(IReadOnlyList<QuoteLineRequest>? Lines);

public enum QuoteOutcome { Ok, Invalid, Rejected }

/// <summary>Result of pricing: a stored quote with its lines, field errors (400) or a contract error code (422).</summary>
public sealed record QuoteResult(
    QuoteOutcome Outcome,
    PackageQuote? Quote = null,
    IReadOnlyList<QuoteLine>? Lines = null,
    IReadOnlyDictionary<string, string>? Errors = null,
    string? Code = null,
    string? Message = null);

public interface IQuoteCalculatorRepository
{
    /// <summary>Stores an issued quote.</summary>
    Task AddAsync(PackageQuote quote, CancellationToken ct = default);

    /// <summary>A stored quote of the account, or null (never another account's).</summary>
    Task<PackageQuote?> FindAsync(Guid accountId, string quoteId, CancellationToken ct = default);
}

public interface IQuoteCalculatorService
{
    /// <summary>Prices the selection on the server (AC-040..AC-043) and stores the quote for 15 minutes.</summary>
    Task<QuoteResult> QuoteAsync(Guid accountId, QuoteRequest? request, CancellationToken ct = default);

    /// <summary>A stored quote of the account as it was priced; null when unknown or another account's, <c>QUOTE_EXPIRED</c> after 15 minutes.</summary>
    Task<QuoteResult?> GetAsync(Guid accountId, string? quoteId, CancellationToken ct = default);
}

/// <summary>
/// Package quote (UC-008; AC-041..AC-043). Reads published packages (US-009), tiers and add-ons (US-008) and prices them with
/// <see cref="QuoteCalculator"/>; the UI only displays what this returns.
/// </summary>
public sealed class QuoteCalculatorService : IQuoteCalculatorService, IApplicationService
{
    public const int MaxLines = 20;
    public const int MaxAddOns = 50;
    public const int MaxIds = PackageSelection.MaxListLength;

    private readonly IQuoteCalculatorRepository _quotes;
    private readonly IPackageRepository _packages;
    private readonly ITierRepository _tiers;
    private readonly ICatalogItemRepository _items;
    private readonly TimeProvider _time;

    public QuoteCalculatorService(IQuoteCalculatorRepository quotes, IPackageRepository packages, ITierRepository tiers,
        ICatalogItemRepository items, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(quotes);
        ArgumentNullException.ThrowIfNull(packages);
        ArgumentNullException.ThrowIfNull(tiers);
        ArgumentNullException.ThrowIfNull(items);
        _quotes = quotes;
        _packages = packages;
        _tiers = tiers;
        _items = items;
        _time = time ?? TimeProvider.System;
    }

    public async Task<QuoteResult> QuoteAsync(Guid accountId, QuoteRequest? request, CancellationToken ct = default)
    {
        if (request?.Lines is not { Count: > 0 } requested)
            return Invalid(new Dictionary<string, string> { ["lines"] = "Add at least one line to price." });
        if (requested.Count > MaxLines)
            return Invalid(new Dictionary<string, string> { ["lines"] = $"At most {MaxLines} lines per quote." });

        var now = _time.GetUtcNow();
        var tiers = (await _tiers.ListTiersAsync(ct)).OrderBy(t => t.SortOrder).ToList();
        var areaNames = (await _tiers.ListRoomTypesAsync(AreaKind.Exterior, ct)).ToDictionary(r => r.Id, r => r.Name);
        var addOnNames = new Dictionary<Guid, string>();
        var priced = new List<QuoteLine>();
        var versions = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var t in tiers) versions.Add($"t:{t.Id:N}:{t.Version}");

        for (var i = 0; i < requested.Count; i++)
        {
            var r = requested[i];
            var key = $"lines[{i}]";
            var errors = ValidateShape(r, key);
            if (errors.Count > 0) return Invalid(errors);
            if (PackageSelection.ParseScope(r.Scope) is not { } scope)
                return Rejected(QuoteCalculator.PartRequired, "Choose at least one part: interior, exterior or both.");

            var package = await _packages.FindAsync(r.PackageId!.Value, ct);
            if (package is null || !package.IsOrderable)
                return Rejected(QuoteCalculator.PackageNotAvailable, "This package is not available, so it cannot be priced.");

            Tier? tier;
            if (r.TierId is { } tid && tid != Guid.Empty)
            {
                tier = tiers.FirstOrDefault(t => t.Id == tid);
                if (tier is null) return Invalid(new Dictionary<string, string> { [$"{key}.tierId"] = "Choose one of the service tiers." });
            }
            else
            {
                tier = tiers.Count == 0 ? null : tiers[tiers.Count / 2]; // the middle tier (Signature) by default
                if (tier is null) return Rejected(QuoteCalculator.PackageNotAvailable, "No service tiers are configured.");
            }

            var allowed = await _tiers.AddOnsAllowedForPackageAsync(package.Id, ct);
            foreach (var a in allowed.Where(a => !addOnNames.ContainsKey(a.CatalogItemId)))
                addOnNames[a.CatalogItemId] = (await _items.FindAsync(a.CatalogItemId, ct))?.Name ?? "Add-on";

            var addOns = (r.AddOns ?? []).Select(a => new AddOnRequest(a.AddOnId!.Value, a.Qty!.Value)).ToList();
            var result = QuoteCalculator.PriceLine($"L{i + 1}", package, tier, scope, r.Rooms, r.RoomTypes ?? [], r.Areas ?? [], allowed, addOns,
                areaNames, addOnNames, now);
            if (result.Errors is { } fieldErrors)
                return Invalid(fieldErrors.ToDictionary(e => $"{key}.{e.Key}", e => e.Value));
            if (result.Line is null) return Rejected(result.Code ?? QuoteCalculator.PackageNotAvailable, result.Message ?? "This selection cannot be priced.");

            priced.Add(result.Line);
            versions.Add($"p:{package.Id:N}:{package.Version}");
            foreach (var a in allowed) versions.Add($"a:{a.Id:N}:{a.Version}");
        }

        var subtotal = priced.Sum(l => l.Subtotal);
        var quote = PackageQuote.Issue(accountId, ConfigVersion(versions), subtotal, JsonSerializer.Serialize(priced), now);
        await _quotes.AddAsync(quote, ct);
        return new QuoteResult(QuoteOutcome.Ok, quote, priced);
    }

    public async Task<QuoteResult?> GetAsync(Guid accountId, string? quoteId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(quoteId) || quoteId.Length > 40) return null;
        if (await _quotes.FindAsync(accountId, quoteId, ct) is not { } quote) return null;
        if (quote.IsExpired(_time.GetUtcNow())) return Rejected("QUOTE_EXPIRED", "This quote expired. Review your selection to get a new price.");
        var lines = JsonSerializer.Deserialize<List<QuoteLine>>(quote.LinesJson) ?? [];
        return new QuoteResult(QuoteOutcome.Ok, quote, lines);
    }

    private static Dictionary<string, string> ValidateShape(QuoteLineRequest r, string key)
    {
        var e = new Dictionary<string, string>();
        if (r.PackageId is null || r.PackageId == Guid.Empty) e[$"{key}.packageId"] = "Choose a package.";
        if (r.RoomTypes is { Count: > MaxIds }) e[$"{key}.roomTypes"] = $"At most {MaxIds} room types.";
        if (r.Areas is { Count: > MaxIds }) e[$"{key}.areas"] = $"At most {MaxIds} areas.";
        if (r.AddOns is { Count: > MaxAddOns }) e[$"{key}.addOns"] = $"At most {MaxAddOns} add-ons.";
        else if (r.AddOns is not null && r.AddOns.Any(a => a is null || a.AddOnId is null || a.AddOnId == Guid.Empty || a.Qty is null))
            e[$"{key}.addOns"] = "Each add-on needs an id and a quantity.";
        return e;
    }

    /// <summary>Deterministic version label of everything the price depends on (packages, add-ons, tiers).</summary>
    private static string ConfigVersion(IEnumerable<string> versions)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('|', versions)));
        return "pv_" + Convert.ToHexString(hash)[..12].ToLowerInvariant();
    }

    private static QuoteResult Invalid(IReadOnlyDictionary<string, string> errors) => new(QuoteOutcome.Invalid, Errors: errors);

    private static QuoteResult Rejected(string code, string message) => new(QuoteOutcome.Rejected, Code: code, Message: message);
}
