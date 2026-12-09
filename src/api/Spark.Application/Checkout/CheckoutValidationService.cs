using System.Text.Json;
using Spark.Application.Cart;
using Spark.Application.Customers;
using Spark.Application.Locations;
using Spark.Application.Loyalty;
using Spark.Application.Pricing;
using Spark.Domain.Checkout;

namespace Spark.Application.Checkout;

/// <summary>One itemized charge of a package line: a part, the extra rooms or an add-on (AC-065).</summary>
public sealed record CheckoutItem(string Kind, string Label, int? Qty, long AmountMinor);

/// <summary>A package line as revalidated at checkout, with its itemization and the date the serving location can start (AC-064, AC-065).</summary>
public sealed record CheckoutLine(
    string LineId, string PackageName, string Season, int Year, string Scope, string Tier, string Description, string? HomeLabel,
    string? Recipient, DateOnly? ServiceDate, IReadOnlyList<CheckoutItem> Items, long PriceMinor);

/// <summary>A discount line; <c>CapApplied</c> is true when the discount cap binds, so the UI can show the "cap applied" note (AC-065).</summary>
public sealed record CheckoutDiscount(Guid RuleId, string Name, decimal Percent, long SavingsMinor, bool CapApplied);

public sealed record CheckoutTax(long TotalMinor, decimal? Rate, string? Jurisdiction, string Label);

/// <summary>One payment of a multi-season or multi-year plan; the amounts of all installments add up to the total exactly (AC-066).</summary>
public sealed record CheckoutInstallment(string Label, string Season, int Year, long AmountMinor);

public sealed record CheckoutSchedule(bool Required, bool Accepted, IReadOnlyList<CheckoutInstallment> Installments, string RenewalTerms);

/// <summary>The validated order summary, in minor units of USD (AC-065).</summary>
public sealed record CheckoutSummary(
    Guid ValidationId, DateTimeOffset ValidatedUtc, DateTimeOffset ExpiresUtc, IReadOnlyList<CheckoutLine> Lines, long SubtotalMinor,
    IReadOnlyList<CheckoutDiscount> Discounts, long DiscountTotalMinor, decimal CapPct, bool CapApplied, int PointsApplied,
    long PointsValueMinor, int PointsBalance, long FeesMinor, CheckoutTax Tax, long TotalDueMinor, CheckoutSchedule Schedule);

/// <summary>What the stored order snapshot keeps: the summary and the tax request and response (AC-068).</summary>
public sealed record CheckoutSnapshot(CheckoutSummary Summary, TaxRequest TaxRequest, TaxResponse TaxResponse);

/// <summary>A difference between what the customer saw before and what the server found now (AC-064).</summary>
public sealed record CheckoutChange(string Kind, string Message, string? From, string? To);

/// <summary>Client input; every field is optional.</summary>
public sealed record CheckoutValidationRequest(Guid? PreviousValidationId, int? PointsToApply, bool? AcceptSchedule);

public enum CheckoutOutcome { Ok, Invalid, Rejected, PriceChanged, TaxUnavailable }

public sealed record CheckoutResult(
    CheckoutOutcome Outcome, CheckoutSummary? Summary = null, IReadOnlyList<CheckoutChange>? Changes = null,
    string? Code = null, string? Message = null, IReadOnlyDictionary<string, string>? Errors = null);

public interface ICheckoutValidationRepository
{
    Task<CheckoutValidation?> FindAsync(Guid accountId, Guid id, CancellationToken ct = default);
    Task AddAsync(CheckoutValidation validation, CancellationToken ct = default);
}

public interface ICheckoutValidationService
{
    /// <summary>Revalidates the whole cart on the server and returns the itemized summary, or why checkout is blocked (UC-013).</summary>
    Task<CheckoutResult> ValidateAsync(Guid accountId, CheckoutValidationRequest? request, CancellationToken ct = default);
}

/// <summary>
/// Checkout validation (UC-013; AC-064..AC-068). Re-checks availability per serving location, dates, package status, prices,
/// promotions and sales tax from the server's own data, so nothing the browser sends is trusted. Sales tax comes only from the tax
/// service: if it fails, checkout is blocked and nothing is stored (no order, no hold, no estimate).
/// </summary>
public sealed class CheckoutValidationService(
    ICartService cart,
    ICustomerProfileService profiles,
    IAvailabilityService availability,
    IQuoteCalculatorService quotes,
    ILoyaltyLedgerService loyalty,
    ITaxService tax,
    ICheckoutValidationRepository repo,
    TimeProvider? time = null) : ICheckoutValidationService, IApplicationService
{
    /// <summary>Value of one loyalty point at checkout, in minor units (500 points = $25.00).</summary>
    public const long PointValueMinor = 5;

    public const string EmptyCart = "CART_EMPTY";
    public const string CartUnavailable = "CART_HAS_UNAVAILABLE_LINES";
    public const string LocationUnavailable = "LOCATION_UNAVAILABLE";
    public const string PriceUnavailable = "PRICE_UNAVAILABLE";
    public const string TaxAddressRequired = "TAX_ADDRESS_REQUIRED";
    public const string TaxUnavailable = "TAX_UNAVAILABLE";
    public const string PriceChanged = "PRICE_CHANGED";

    public const string RenewalTerms =
        "Your plan covers several seasons or years and is paid in the installments shown. Each season is scheduled and charged separately. " +
        "Renewal is opt-in: nothing renews automatically unless you turn on auto-renew, and you can turn it off at any time.";

    private static readonly string[] SeasonOrder = ["Spring", "Summer", "Fall", "Christmas"];
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    public async Task<CheckoutResult> ValidateAsync(Guid accountId, CheckoutValidationRequest? request, CancellationToken ct = default)
    {
        if (request?.PointsToApply is < 0)
            return new CheckoutResult(CheckoutOutcome.Invalid, Errors: new Dictionary<string, string> { ["pointsToApply"] = "Points cannot be negative." });

        var read = await cart.GetAsync(accountId, CartService.GroupByHome, ct);
        if (read.Cart is not { } c || c.LineCount == 0)
            return Reject(EmptyCart, "Your cart is empty.");
        if (c.UnavailableCount > 0)
            return Reject(CartUnavailable, "Some packages are no longer available. Remove or replace them in your cart before you check out.");

        var lines = c.Groups.SelectMany(g => g.Lines).ToList();

        // Availability and dates per serving location (AC-064).
        var dates = new Dictionary<Guid, DateOnly?>();
        foreach (var homeId in lines.Where(l => l.HomeId is not null).Select(l => l.HomeId!.Value).Distinct())
        {
            var home = await availability.CheckHomeAsync(accountId, homeId, ct);
            if (home.Outcome != AvailabilityOutcome.Ok || home.Availability is not { Serviceable: true, NextBookableDate: { } next })
                return Reject(LocationUnavailable, "We cannot schedule one of your homes right now. Check its address and the available dates.");
            dates[homeId] = next;
        }

        // Prices and the itemization come from the pricing engine again, never from the client (AC-064, AC-065).
        var quote = await quotes.QuoteAsync(accountId, new QuoteRequest(lines.Select(ToQuoteLine).ToList()), ct);
        if (quote.Outcome != QuoteOutcome.Ok || quote.Lines is not { } quoted || quoted.Count != lines.Count)
            return Reject(PriceUnavailable, quote.Message ?? "We could not price your cart. Review it and try again.");

        var addressHome = lines.FirstOrDefault(l => l.HomeId is not null)?.HomeId;
        if (addressHome is null)
            return Reject(TaxAddressRequired, "Add a home with a service address so sales tax can be calculated.");
        var homeDto = await profiles.GetHomeAsync(accountId, addressHome.Value, ct);
        if (homeDto.Outcome != CustomerOutcome.Ok || homeDto.Value is not { } h)
            return Reject(TaxAddressRequired, "Add a home with a service address so sales tax can be calculated.");

        // Discounts are spread over the lines so the taxable amount of each line is what the customer really pays.
        var prices = lines.Select(l => l.PriceMinor).ToArray();
        var discountShare = Allocate(c.DiscountTotalMinor, prices);
        var nets = prices.Select((p, i) => p - discountShare[i]).ToArray();
        var taxRequest = new TaxRequest(
            new TaxAddress(h.Street, h.City, h.State, h.Zip, h.Country),
            lines.Select((l, i) => new TaxLineRequest(l.Id.ToString(), l.PackageName, nets[i])).ToList());

        TaxResponse taxResponse;
        try
        {
            taxResponse = await tax.CalculateAsync(taxRequest, ct);
        }
        catch (TaxServiceUnavailableException)
        {
            return new CheckoutResult(CheckoutOutcome.TaxUnavailable, Code: TaxUnavailable,
                Message: "We cannot calculate sales tax right now. Checkout is paused and we never guess tax. Please try again in a moment. Your cart is saved.");
        }
        if (taxResponse is null || taxResponse.TotalTaxMinor < 0)
            return new CheckoutResult(CheckoutOutcome.TaxUnavailable, Code: TaxUnavailable,
                Message: "We cannot calculate sales tax right now. Checkout is paused and we never guess tax. Please try again in a moment. Your cart is saved.");

        // Points reduce what is left to pay; they never change the taxable amount.
        var beforePoints = c.TotalDueMinor + taxResponse.TotalTaxMinor;
        var balance = (await loyalty.GetSummaryAsync(accountId, ct)).Balance;
        var points = (int)Math.Min(Math.Min(request?.PointsToApply ?? 0, Math.Max(balance, 0)), beforePoints / PointValueMinor);
        var pointsValue = points * PointValueMinor;
        var total = beforePoints - pointsValue;

        var lineTax = TaxPerLine(lines, nets, taxResponse);
        var checkoutLines = lines.Select((l, i) => ToLine(l, quoted[i], l.HomeId is { } id ? dates.GetValueOrDefault(id) : null)).ToList();
        var schedule = BuildSchedule(lines, nets, lineTax, total, request?.AcceptSchedule == true);

        var now = _time.GetUtcNow();
        var id0 = Guid.NewGuid();
        var summary = new CheckoutSummary(
            id0, now, now + CheckoutValidation.Window, checkoutLines, c.SubtotalMinor,
            c.Discounts.Select(d => new CheckoutDiscount(d.RuleId, d.Name, d.Percent, d.Savings, c.CapApplied)).ToList(),
            c.DiscountTotalMinor, c.CapPct, c.CapApplied, points, pointsValue, balance, 0,
            new CheckoutTax(taxResponse.TotalTaxMinor, taxResponse.Rate, taxResponse.Jurisdiction, TaxLabel(taxResponse, h.State)), total, schedule);

        var previous = request?.PreviousValidationId is { } prevId ? await repo.FindAsync(accountId, prevId, ct) : null;
        var changes = previous is null ? [] : Compare(Read(previous.SnapshotJson)?.Summary, summary);

        var entity = CheckoutValidation.Create(accountId, total, taxResponse.TotalTaxMinor,
            JsonSerializer.Serialize(new CheckoutSnapshot(summary, taxRequest, taxResponse)), schedule.Accepted, now);
        await repo.AddAsync(entity, ct);
        summary = summary with { ValidationId = entity.Id };

        return changes.Count > 0
            ? new CheckoutResult(CheckoutOutcome.PriceChanged, summary, changes, PriceChanged, "Something changed. Review the new total before paying.")
            : new CheckoutResult(CheckoutOutcome.Ok, summary);
    }

    private static CheckoutResult Reject(string code, string message) => new(CheckoutOutcome.Rejected, Code: code, Message: message);

    private static CheckoutSnapshot? Read(string json)
    {
        try { return JsonSerializer.Deserialize<CheckoutSnapshot>(json); }
        catch (JsonException) { return null; }
    }

    private static string TaxLabel(TaxResponse t, string state)
    {
        var place = !string.IsNullOrWhiteSpace(t.Jurisdiction) ? t.Jurisdiction! : state;
        return t.Rate is { } r ? $"Sales tax (tax service, {place} {r.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)}%)" : $"Sales tax (tax service, {place})";
    }

    private static QuoteLineRequest ToQuoteLine(CartLineView l) =>
        new(l.PackageId, l.Scope, l.TierId, l.Rooms, l.RoomTypes.Select(r => r.Id).ToList(), l.Areas.Select(a => a.Id).ToList(),
            l.AddOns.Select(a => new QuoteAddOnRequest(a.AddOnId, a.Qty)).ToList());

    private static CheckoutLine ToLine(CartLineView l, Spark.Domain.Pricing.QuoteLine q, DateOnly? date)
    {
        var items = new List<CheckoutItem>();
        if (q.Interior is { } i)
        {
            items.Add(new CheckoutItem("INTERIOR", "Interior", i.Rooms, i.Base));
            if (i.ExtraRooms > 0) items.Add(new CheckoutItem("EXTRA_ROOMS", "Extra rooms", i.ExtraRooms, i.ExtraRoomsTotal));
        }
        if (q.Exterior is { } e) items.Add(new CheckoutItem("EXTERIOR", "Exterior", null, e.Total));
        items.AddRange(q.AddOns.Select(a => new CheckoutItem("ADD_ON", a.Name, a.Qty, a.Total)));
        var scope = l.Scope switch { "INTERIOR" => "interior only", "EXTERIOR" => "exterior only", _ => "interior + exterior" };
        var owner = l.HomeLabel ?? (l.Recipient is null ? null : $"gift for {l.Recipient}");
        var description = $"{l.PackageName}, {l.Season} {l.Year}, {scope}, {Cap(q.Tier)}{(l.Rooms is { } r && l.Scope != "EXTERIOR" ? $", {r} rooms" : "")}{(owner is null ? "" : $", {owner}")}";
        return new CheckoutLine(l.Id.ToString(), l.PackageName, l.Season, l.Year, l.Scope, Cap(q.Tier), description, l.HomeLabel, l.Recipient, date, items, l.PriceMinor);

        static string Cap(string t) => string.IsNullOrEmpty(t) ? t : char.ToUpperInvariant(t[0]) + t[1..].ToLowerInvariant();
    }

    /// <summary>Splits <paramref name="total"/> in proportion to <paramref name="weights"/>; the parts always add up to the total exactly.</summary>
    public static long[] Allocate(long total, IReadOnlyList<long> weights)
    {
        var result = new long[weights.Count];
        if (weights.Count == 0) return result;
        var sum = weights.Sum();
        long given = 0;
        for (var i = 0; i < weights.Count; i++)
        {
            result[i] = sum > 0 ? total * weights[i] / sum : 0;
            given += result[i];
        }
        result[^1] += total - given;
        return result;
    }

    private static long[] TaxPerLine(IReadOnlyList<CartLineView> lines, long[] nets, TaxResponse t)
    {
        var byId = t.Lines.GroupBy(x => x.LineId).ToDictionary(g => g.Key, g => g.Sum(x => x.TaxMinor));
        return lines.All(l => byId.ContainsKey(l.Id.ToString())) && byId.Values.Sum() == t.TotalTaxMinor
            ? lines.Select(l => byId[l.Id.ToString()]).ToArray()
            : Allocate(t.TotalTaxMinor, nets);
    }

    /// <summary>One installment per season and year, ordered by time; shown and accepted when the plan spans more than one season or year (AC-066).</summary>
    private static CheckoutSchedule BuildSchedule(IReadOnlyList<CartLineView> lines, long[] nets, long[] lineTax, long total, bool accepted)
    {
        var weights = lines.Select((l, i) => (l.Season, l.Year, Weight: nets[i] + lineTax[i])).ToList();
        var groups = weights.GroupBy(w => (w.Season, w.Year))
            .OrderBy(g => g.Key.Year).ThenBy(g => Math.Max(Array.IndexOf(SeasonOrder, g.Key.Season), 0)).ToList();
        var amounts = Allocate(total, groups.Select(g => g.Sum(x => x.Weight)).ToList());
        var installments = groups.Select((g, i) => new CheckoutInstallment($"{g.Key.Season} {g.Key.Year}", g.Key.Season, g.Key.Year, amounts[i])).ToList();
        var required = groups.Count > 1;
        return new CheckoutSchedule(required, required && accepted, installments, RenewalTerms);
    }

    private static List<CheckoutChange> Compare(CheckoutSummary? before, CheckoutSummary now)
    {
        var list = new List<CheckoutChange>();
        if (before is null) return list;
        foreach (var l in now.Lines)
        {
            var old = before.Lines.FirstOrDefault(x => x.LineId == l.LineId);
            if (old is null) { list.Add(new CheckoutChange("LINE", $"{l.PackageName} was added to the order.", null, l.LineId)); continue; }
            if (old.PriceMinor != l.PriceMinor)
                list.Add(new CheckoutChange("PRICE", $"Price of {l.PackageName} changed from {Usd(old.PriceMinor)} to {Usd(l.PriceMinor)}.", Usd(old.PriceMinor), Usd(l.PriceMinor)));
            if (old.ServiceDate != l.ServiceDate)
                list.Add(new CheckoutChange("DATE", $"Date for {l.PackageName} changed from {Day(old.ServiceDate)} to {Day(l.ServiceDate)}.", Day(old.ServiceDate), Day(l.ServiceDate)));
        }
        foreach (var gone in before.Lines.Where(o => now.Lines.All(l => l.LineId != o.LineId)))
            list.Add(new CheckoutChange("LINE", $"{gone.PackageName} is no longer part of the order.", gone.LineId, null));
        if (before.DiscountTotalMinor != now.DiscountTotalMinor)
            list.Add(new CheckoutChange("PROMOTION", $"Discounts changed from {Usd(before.DiscountTotalMinor)} to {Usd(now.DiscountTotalMinor)}.", Usd(before.DiscountTotalMinor), Usd(now.DiscountTotalMinor)));
        if (before.Tax.TotalMinor != now.Tax.TotalMinor)
            list.Add(new CheckoutChange("TAX", $"Sales tax changed from {Usd(before.Tax.TotalMinor)} to {Usd(now.Tax.TotalMinor)}.", Usd(before.Tax.TotalMinor), Usd(now.Tax.TotalMinor)));
        if (before.TotalDueMinor != now.TotalDueMinor && list.Count > 0)
            list.Add(new CheckoutChange("TOTAL", $"Total due changed from {Usd(before.TotalDueMinor)} to {Usd(now.TotalDueMinor)}.", Usd(before.TotalDueMinor), Usd(now.TotalDueMinor)));
        return list;
    }

    private static string Usd(long minor) =>
        $"{(minor < 0 ? "-" : "")}${(Math.Abs(minor) / 100).ToString("N0", System.Globalization.CultureInfo.InvariantCulture)}.{Math.Abs(minor) % 100:00}";

    private static string Day(DateOnly? d) => d?.ToString("MMM d", System.Globalization.CultureInfo.InvariantCulture) ?? "not scheduled";
}
