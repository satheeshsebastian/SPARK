using System.Text.Json;
using System.Text.RegularExpressions;
using Spark.Application.AdminPricing;
using Spark.Application.Cart;
using Spark.Application.Catalog;
using Spark.Application.Checkout;
using Spark.Application.Customers;
using Spark.Application.Gifts;
using Spark.Application.Packages;
using Spark.Domain.Catalog;
using Spark.Domain.Orders;
using Spark.Domain.Packages;
using Spark.Domain.Payments;

namespace Spark.Application.Payments;

/// <summary>Client input for starting a hosted payment. <c>ValidationId</c> is the checkout validation the customer reviewed (SCR-021).</summary>
public sealed record CreatePaymentSessionRequest(Guid? ValidationId, string? PayMode, string? Cadence, bool? AutoRenewOptIn);

/// <summary>One line of the booking summary, built from the immutable snapshot.</summary>
public sealed record BookingLine(string Description, DateOnly? ServiceDate, string Text);

/// <summary>The next installment the customer will be charged (installments only).</summary>
public sealed record NextCharge(string Label, long AmountMinor);

/// <summary>A payment session as the customer sees it. The snapshot is only included once the order is CONFIRMED; the saved payment method is never exposed.</summary>
public sealed record PaymentSessionView(
    Guid Id, string Status, string PayMode, string? Cadence, bool AutoRenewOptIn, int InstallmentCount, long AmountDueNowMinor, long TotalMinor,
    string? OrderNumber, string CustomerName, string Email, IReadOnlyList<BookingLine> BookingSummary, bool HoldReleased, bool PaymentMethodSaved,
    bool ReceiptSent, string? FailureReason, NextCharge? Next, OrderSnapshot? Snapshot);

public enum PaymentOutcome { Ok, Invalid, NotFound, Rejected, Conflict }

public sealed record PaymentSessionResult(
    PaymentOutcome Outcome, PaymentSessionView? Session = null, string? HostedUrl = null, IReadOnlyDictionary<string, string>? Errors = null,
    string? Code = null, string? Message = null);

public enum WebhookOutcome { Processed, Duplicate, Ignored, InvalidSignature, Invalid }

public sealed record WebhookResult(WebhookOutcome Outcome, string? Status = null);

public interface IPaymentSessionRepository
{
    /// <summary>Read-only lookup scoped to the owner.</summary>
    Task<PaymentSession?> FindAsync(Guid accountId, Guid id, CancellationToken ct = default);
    /// <summary>Tracked lookup by the provider's session id, for webhook updates.</summary>
    Task<PaymentSession?> FindByProviderSessionAsync(string providerSessionId, CancellationToken ct = default);
    Task AddAsync(PaymentSession session, CancellationToken ct = default);
    Task SaveAsync(PaymentSession session, CancellationToken ct = default);
}

public interface IPaymentSessionService
{
    /// <summary>Starts the provider-hosted payment for a validated checkout; no card data crosses the API (AC-071).</summary>
    Task<PaymentSessionResult> CreateAsync(Guid accountId, CreatePaymentSessionRequest? request, CancellationToken ct = default);

    /// <summary>The session and, once confirmed, the order with its immutable snapshot.</summary>
    Task<PaymentSessionResult> GetAsync(Guid accountId, Guid sessionId, CancellationToken ct = default);

    /// <summary>Applies the provider's signed webhook: idempotent on the provider event id (AC-069, AC-070, AC-072).</summary>
    Task<WebhookResult> HandleWebhookAsync(string rawBody, string? signature, CancellationToken ct = default);
}

/// <summary>
/// Hosted payment, order finalization and the package snapshot (UC-013; AC-069..AC-074). A session is created from a reviewed checkout
/// validation and sent to the provider's hosted page. The signed webhook finalizes the order: pay-in-full is CONFIRMED with one payment,
/// installments after the first installment with the provider's payment-method token stored. A failed or abandoned payment finalizes nothing and
/// releases the held capacity. The order snapshot is built from the cart and the package at the moment the session is created, so later edits to
/// the package never reach the order, its receipt or its booking summary.
/// </summary>
public sealed partial class PaymentSessionService : IPaymentSessionService, IApplicationService
{
    public const string CartChanged = "CART_CHANGED";
    public const string ValidationExpired = "VALIDATION_EXPIRED";
    public const string PackageMissing = "PACKAGE_NOT_FOUND";

    /// <summary>How long the provider-hosted session, and with it the held capacity, lasts.</summary>
    public static readonly TimeSpan SessionLifetime = TimeSpan.FromMinutes(30);

    [GeneratedRegex("^[A-Z_]{1,30}$")]
    private static partial Regex CadencePattern();

    private readonly ICheckoutValidationRepository _validations;
    private readonly ICartService _cart;
    private readonly IPackageRepository _packages;
    private readonly ITierRepository _tiers;
    private readonly ICatalogItemRepository _items;
    private readonly IPricingConfigService _pricing;
    private readonly IPaymentProvider _provider;
    private readonly IPaymentSessionRepository _sessions;
    private readonly IGiftService _gifts;
    private readonly ICustomerProfileService _profiles;
    private readonly IReceiptSender _receipts;
    private readonly TimeProvider _time;

    public PaymentSessionService(
        ICheckoutValidationRepository validations, ICartService cart, IPackageRepository packages, ITierRepository tiers,
        ICatalogItemRepository items, IPricingConfigService pricing, IPaymentProvider provider, IPaymentSessionRepository sessions,
        IGiftService gifts, ICustomerProfileService profiles, IReceiptSender receipts, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(validations);
        ArgumentNullException.ThrowIfNull(cart);
        ArgumentNullException.ThrowIfNull(packages);
        ArgumentNullException.ThrowIfNull(tiers);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(pricing);
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(sessions);
        ArgumentNullException.ThrowIfNull(gifts);
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(receipts);
        _validations = validations;
        _cart = cart;
        _packages = packages;
        _tiers = tiers;
        _items = items;
        _pricing = pricing;
        _provider = provider;
        _sessions = sessions;
        _gifts = gifts;
        _profiles = profiles;
        _receipts = receipts;
        _time = time ?? TimeProvider.System;
    }

    public async Task<PaymentSessionResult> CreateAsync(Guid accountId, CreatePaymentSessionRequest? request, CancellationToken ct = default)
    {
        var errors = new Dictionary<string, string>();
        var mode = request?.PayMode?.Trim().ToUpperInvariant();
        if (request?.ValidationId is null || request.ValidationId == Guid.Empty) errors["validationId"] = "Review your order before you pay.";
        if (mode is not (PayModes.Full or PayModes.Installments)) errors["payMode"] = "Choose pay in full or installments.";
        var cadence = string.IsNullOrWhiteSpace(request?.Cadence) ? null : request.Cadence.Trim().ToUpperInvariant();
        if (cadence is not null && !CadencePattern().IsMatch(cadence)) errors["cadence"] = "Choose a valid installment cadence.";
        if (errors.Count > 0) return new PaymentSessionResult(PaymentOutcome.Invalid, Errors: errors);

        var now = _time.GetUtcNow();
        if (await _validations.FindAsync(accountId, request!.ValidationId!.Value, ct) is not { } validation)
            return new PaymentSessionResult(PaymentOutcome.NotFound, Code: "VALIDATION_NOT_FOUND", Message: "We could not find that checkout. Review your order again.");
        if (validation.IsExpired(now))
            return new PaymentSessionResult(PaymentOutcome.Conflict, Code: ValidationExpired, Message: "Your checkout expired. Review your order again before you pay.");
        var stored = ReadValidation(validation.SnapshotJson);
        if (stored is null)
            return new PaymentSessionResult(PaymentOutcome.Rejected, Code: "VALIDATION_UNREADABLE", Message: "We could not read that checkout. Review your order again.");

        var cartRead = await _cart.GetAsync(accountId, CartService.GroupByHome, ct);
        var cartLines = cartRead.Cart?.Groups.SelectMany(g => g.Lines).ToDictionary(l => l.Id) ?? [];
        var summary = stored.Summary;
        foreach (var line in summary.Lines)
            if (!Guid.TryParse(line.LineId, out var lid) || !cartLines.TryGetValue(lid, out var cl) || !cl.Available || cl.PriceMinor != line.PriceMinor)
                return new PaymentSessionResult(PaymentOutcome.Conflict, Code: CartChanged, Message: "Your cart changed since you reviewed it. Review your order again.");

        var snapshot = await BuildSnapshotAsync(summary, stored.TaxResponse, cartLines, ct);
        if (snapshot is null)
            return new PaymentSessionResult(PaymentOutcome.Conflict, Code: PackageMissing, Message: "A package in your cart can no longer be found. Review your order again.");

        var installments = summary.Schedule.Installments;
        var due = mode == PayModes.Installments && installments.Count > 0 ? installments[0].AmountMinor : summary.TotalDueMinor;
        var count = mode == PayModes.Installments ? Math.Max(installments.Count, 1) : 1;
        var id = Guid.NewGuid();
        var hosted = await _provider.CreateHostedSessionAsync(
            new HostedSessionRequest(id, due, PaymentSession.Currency, mode!, "SPARK Seasonal Decorating"), ct);
        var session = PaymentSession.Create(id, accountId, validation.Id, mode!, cadence, request.AutoRenewOptIn == true && mode == PayModes.Installments,
            count, due, summary.TotalDueMinor, hosted.ProviderSessionId, snapshot.ToJson(), now, SessionLifetime);
        await _sessions.AddAsync(session, ct);
        return new PaymentSessionResult(PaymentOutcome.Ok, await ToViewAsync(session, ct), hosted.HostedUrl);
    }

    public async Task<PaymentSessionResult> GetAsync(Guid accountId, Guid sessionId, CancellationToken ct = default)
    {
        if (await _sessions.FindAsync(accountId, sessionId, ct) is not { } session)
            return new PaymentSessionResult(PaymentOutcome.NotFound, Code: "PAYMENT_SESSION_NOT_FOUND", Message: "We could not find that payment.");
        return new PaymentSessionResult(PaymentOutcome.Ok, await ToViewAsync(session, ct));
    }

    public async Task<WebhookResult> HandleWebhookAsync(string rawBody, string? signature, CancellationToken ct = default)
    {
        var ev = _provider.VerifyWebhook(rawBody ?? "", signature);
        if (ev is null) return new WebhookResult(WebhookOutcome.InvalidSignature);
        if (await _sessions.FindByProviderSessionAsync(ev.ProviderSessionId, ct) is not { } session)
            return new WebhookResult(WebhookOutcome.Ignored);

        if (session.LastEventId == ev.EventId)
        {
            // A repeat of an applied event changes nothing; only a receipt that failed to send is retried.
            if (session.Status == PaymentStatus.Confirmed && session.ReceiptSentUtc is null) await CompleteOrderAsync(session, ct);
            return new WebhookResult(WebhookOutcome.Duplicate, session.Status);
        }
        if (session.Status != PaymentStatus.Pending) return new WebhookResult(WebhookOutcome.Ignored, session.Status);

        var now = _time.GetUtcNow();
        switch (ev.Type)
        {
            case ProviderEventTypes.PaymentSucceeded:
                if (session.PayMode == PayModes.Installments && !PaymentSession.IsValidToken(ev.PaymentMethodToken))
                    return new WebhookResult(WebhookOutcome.Invalid, session.Status);
                session.Confirm(ev.EventId, ev.PaymentMethodToken, now);
                await _sessions.SaveAsync(session, ct);
                await CompleteOrderAsync(session, ct);
                break;
            case ProviderEventTypes.PaymentFailed:
                session.Fail(ev.EventId, ev.FailureReason, now);
                await _sessions.SaveAsync(session, ct);
                break;
            case ProviderEventTypes.SessionCancelled or ProviderEventTypes.SessionExpired:
                session.Abandon(ev.EventId, now);
                await _sessions.SaveAsync(session, ct);
                break;
            default:
                return new WebhookResult(WebhookOutcome.Ignored, session.Status);
        }
        return new WebhookResult(WebhookOutcome.Processed, session.Status);
    }

    /// <summary>After payment: schedules paid gifts, empties the paid cart lines and emails the receipt built from the snapshot (AC-069).</summary>
    private async Task CompleteOrderAsync(PaymentSession session, CancellationToken ct)
    {
        var snapshot = OrderSnapshot.FromJson(session.SnapshotJson);
        if (snapshot is null) return;
        foreach (var line in snapshot.Lines)
        {
            await _gifts.MarkPaidAsync(session.AccountId, line.LineId, ct);
            await _cart.RemoveAsync(session.AccountId, line.LineId, null, ct);
        }
        if (session.ReceiptSentUtc is not null) return;
        var profile = await _profiles.GetProfileAsync(session.AccountId, ct);
        var message = new ReceiptMessage(profile.Email, profile.Name, session.OrderNumber!, Booking(snapshot).Select(b => b.Text).ToList(),
            PaymentText(session), session.TotalMinor);
        if (await _receipts.SendAsync(message, ct))
        {
            session.MarkReceiptSent(_time.GetUtcNow());
            await _sessions.SaveAsync(session, ct);
        }
    }

    private async Task<PaymentSessionView> ToViewAsync(PaymentSession s, CancellationToken ct)
    {
        var profile = await _profiles.GetProfileAsync(s.AccountId, ct);
        var snapshot = OrderSnapshot.FromJson(s.SnapshotJson);
        var confirmed = s.Status == PaymentStatus.Confirmed;
        NextCharge? next = null;
        if (s.PayMode == PayModes.Installments)
        {
            var v = await _validations.FindAsync(s.AccountId, s.ValidationId, ct);
            var plan = v is null ? null : ReadValidation(v.SnapshotJson)?.Summary.Schedule.Installments;
            if (plan is { Count: > 1 }) next = new NextCharge(plan[1].Label, plan[1].AmountMinor);
        }
        return new PaymentSessionView(
            s.Id, s.Status, s.PayMode, s.Cadence, s.AutoRenewOptIn, s.InstallmentCount, s.AmountDueNowMinor, s.TotalMinor,
            s.OrderNumber, profile.Name, profile.Email, snapshot is null ? [] : Booking(snapshot), s.HoldReleasedUtc is not null,
            s.PaymentMethodToken is not null, s.ReceiptSentUtc is not null, s.FailureReason, next, confirmed ? snapshot : null);
    }

    private static IReadOnlyList<BookingLine> Booking(OrderSnapshot snapshot) =>
        snapshot.Lines.Select(l => new BookingLine(l.Description, l.ServiceDate,
            $"{l.Description} - {(l.ServiceDate is { } d ? d.ToString("MMM d", System.Globalization.CultureInfo.InvariantCulture) : "date to be scheduled")}")).ToList();

    private static string PaymentText(PaymentSession s) => s.PayMode == PayModes.Installments
        ? $"Installments ({s.InstallmentCount}): {Usd(s.AmountDueNowMinor)} paid today of {Usd(s.TotalMinor)}"
        : $"Paid in full: {Usd(s.TotalMinor)}";

    private static string Usd(long minor) =>
        $"${(minor / 100).ToString("N0", System.Globalization.CultureInfo.InvariantCulture)}.{minor % 100:00}";

    private static CheckoutSnapshot? ReadValidation(string json)
    {
        try { return JsonSerializer.Deserialize<CheckoutSnapshot>(json); }
        catch (JsonException) { return null; }
    }

    private async Task<OrderSnapshot?> BuildSnapshotAsync(
        CheckoutSummary summary, TaxResponse tax, IReadOnlyDictionary<Guid, CartLineView> cartLines, CancellationToken ct)
    {
        var rooms = (await _tiers.ListRoomTypesAsync(AreaKind.Interior, ct)).ToDictionary(r => r.Id, r => r.Name);
        var areas = (await _tiers.ListRoomTypesAsync(AreaKind.Exterior, ct)).ToDictionary(r => r.Id, r => r.Name);
        var itemCache = new Dictionary<Guid, (string Name, string Sku)>();
        var prices = summary.Lines.Select(l => l.PriceMinor).ToArray();
        var discountShares = summary.Discounts.Select(d => CheckoutValidationService.Allocate(d.SavingsMinor, prices)).ToList();
        var nets = prices.Select((p, i) => p - discountShares.Sum(s => s[i])).ToArray();
        var taxByLine = tax.Lines.GroupBy(x => x.LineId).ToDictionary(g => g.Key, g => g.Sum(x => x.TaxMinor));
        var lineTax = summary.Lines.All(l => taxByLine.ContainsKey(l.LineId)) && taxByLine.Values.Sum() == summary.Tax.TotalMinor
            ? summary.Lines.Select(l => taxByLine[l.LineId]).ToArray()
            : CheckoutValidationService.Allocate(summary.Tax.TotalMinor, nets);

        var lines = new List<SnapshotLine>();
        for (var i = 0; i < summary.Lines.Count; i++)
        {
            var line = summary.Lines[i];
            var cl = cartLines[Guid.Parse(line.LineId)];
            if (await _packages.FindAsync(cl.PackageId, ct) is not { } package) return null;

            var includesInterior = cl.Scope != "EXTERIOR";
            var includesExterior = cl.Scope != "INTERIOR";
            var selectedRooms = cl.RoomTypes.Select(r => r.Id).ToHashSet();
            var selectedAreas = cl.Areas.Select(a => a.Id).ToHashSet();

            SnapshotInterior? interior = null;
            if (includesInterior)
            {
                var baseItem = line.Items.FirstOrDefault(x => x.Kind == "INTERIOR");
                var extra = line.Items.FirstOrDefault(x => x.Kind == "EXTRA_ROOMS");
                var extraQty = extra?.Qty ?? 0;
                var scopes = package.Part(PackagePartKind.Interior).Scopes.Where(s => selectedRooms.Contains(s.RefId));
                interior = new SnapshotInterior(
                    package.DefaultRooms, cl.Rooms ?? package.DefaultRooms, cl.RoomTypes.Select(r => r.Name).ToList(), Money(baseItem?.AmountMinor ?? 0),
                    extraQty, Money(extraQty > 0 ? extra!.AmountMinor / extraQty : 0),
                    await ItemsAsync(scopes, rooms, cl.TierId, itemCache, ct));
            }

            SnapshotExterior? exterior = null;
            if (includesExterior)
            {
                var scopes = package.Part(PackagePartKind.Exterior).Scopes.Where(s => !s.Optional || selectedAreas.Contains(s.RefId)).ToList();
                exterior = new SnapshotExterior(
                    scopes.Select(s => areas.GetValueOrDefault(s.RefId, "Area")).ToList(),
                    Money(line.Items.FirstOrDefault(x => x.Kind == "EXTERIOR")?.AmountMinor ?? 0),
                    await ItemsAsync(scopes, areas, cl.TierId, itemCache, ct));
            }

            var addOns = line.Items.Where(x => x.Kind == "ADD_ON")
                .Select(x => new SnapshotAddOn(x.Label, x.Qty ?? 1, Money(x.Qty is > 0 ? x.AmountMinor / x.Qty.Value : x.AmountMinor), Money(x.AmountMinor))).ToList();
            var discounts = summary.Discounts.Select((d, n) => new SnapshotDiscount(d.Name, Money(discountShares[n][i]))).Where(d => d.Amount.Minor != 0).ToList();
            lines.Add(new SnapshotLine(
                Guid.Parse(line.LineId), package.Id, package.Name, package.Version, package.Collection, line.Season, line.Year, line.Tier, line.Scope, cl.Parts,
                line.Description, line.ServiceDate, line.HomeLabel, line.Recipient, interior, exterior, addOns, Money(line.PriceMinor), discounts,
                new SnapshotTax(Money(lineTax[i]), summary.Tax.Rate, summary.Tax.Jurisdiction), Money(nets[i] + lineTax[i])));
        }

        var config = (await _pricing.GetAsync(null, ct)).Active.Version;
        return new OrderSnapshot(
            OrderSnapshot.CurrentVersion, $"pv_{config}", PaymentSession.Currency, lines, Money(summary.SubtotalMinor), Money(summary.DiscountTotalMinor),
            Money(summary.PointsValueMinor), Money(summary.FeesMinor), Money(summary.Tax.TotalMinor), Money(summary.TotalDueMinor), tax.Reference);
    }

    private async Task<IReadOnlyList<SnapshotItem>> ItemsAsync(
        IEnumerable<PackageScope> scopes, IReadOnlyDictionary<Guid, string> names, Guid? tierId, Dictionary<Guid, (string Name, string Sku)> cache, CancellationToken ct)
    {
        var result = new List<SnapshotItem>();
        if (tierId is null) return result;
        foreach (var scope in scopes)
            foreach (var item in scope.Items.Where(i => i.TierId == tierId))
            {
                if (!cache.TryGetValue(item.CatalogItemId, out var meta))
                {
                    var found = await _items.FindAsync(item.CatalogItemId, ct);
                    cache[item.CatalogItemId] = meta = (found?.Name ?? "Item", found?.Sku ?? "");
                }
                result.Add(new SnapshotItem(names.GetValueOrDefault(scope.RefId, "Scope"), meta.Name, meta.Sku, item.Quantity, item.QualityNote));
            }
        return result;
    }

    private static SnapshotMoney Money(long minor) => new(minor, PaymentSession.Currency);
}
