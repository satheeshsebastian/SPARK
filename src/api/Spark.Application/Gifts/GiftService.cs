using Spark.Application.AdminPricing;
using Spark.Application.Cart;
using Spark.Application.Locations;
using Spark.Domain.Gifts;

namespace Spark.Application.Gifts;

/// <summary>A gift as the purchaser submits it: the package selection (a cart line spec), the recipient, message, send date and terms acceptance.</summary>
public sealed record GiftSpec(
    CartLineSpec? Selection, string? RecipientEmail, string? RecipientName, string? Message, DateOnly? SendDate, bool? TermsAccepted);

/// <summary>A service area the gift can be redeemed in.</summary>
public sealed record GiftServiceArea(string Name, IReadOnlyList<string> PostalCodes);

/// <summary>What the purchaser must see, and accept, before paying (AC-063): the non-refundable term, the admin's gift terms and the service-area restrictions.</summary>
public sealed record GiftTermsView(
    int Version, string NonRefundable, string Terms, IReadOnlyList<string> Restrictions, IReadOnlyList<GiftServiceArea> ServiceAreas, DateOnly EarliestSendDate, DateOnly LatestSendDate);

public enum GiftOutcome { Ok, Invalid, NotFound, Rejected }

/// <summary>Result of creating a gift: the stored gift and the cart (with the new gift line) after success.</summary>
public sealed record GiftResult(
    GiftOutcome Outcome, Gift? Gift = null, CartView? Cart = null, IReadOnlyDictionary<string, string>? Errors = null,
    string? Code = null, string? Message = null);

public interface IGiftRepository
{
    Task AddAsync(Gift gift, CancellationToken ct = default);
    Task<Gift?> FindByCartLineAsync(Guid accountId, Guid cartLineId, CancellationToken ct = default);
    /// <summary>Paid gifts not yet sent whose send date is on or before the day.</summary>
    Task<IReadOnlyList<Gift>> ListScheduledAsync(DateOnly onOrBefore, CancellationToken ct = default);
    Task SaveAsync(Gift gift, CancellationToken ct = default);
}

/// <summary>Delivers the digital gift to the recipient. Returns false when delivery failed so the gift is retried on the next run.</summary>
public interface IGiftNotifier
{
    Task<bool> SendAsync(Gift gift, CancellationToken ct = default);
}

public interface IGiftService
{
    /// <summary>The restrictions and terms to show before any payment (AC-063).</summary>
    Task<GiftTermsView> GetTermsAsync(CancellationToken ct = default);

    /// <summary>Stores the gift with its package selection (AC-062) and puts it in the cart; the terms must be accepted (AC-063).</summary>
    Task<GiftResult> CreateAsync(Guid accountId, GiftSpec? spec, CancellationToken ct = default);

    /// <summary>Called by checkout when the gift's cart line is paid: the gift is then scheduled for its send date.</summary>
    Task<bool> MarkPaidAsync(Guid accountId, Guid cartLineId, CancellationToken ct = default);

    /// <summary>Sends every paid gift whose send date has come and returns how many were sent (AC-062).</summary>
    Task<int> SendDueAsync(CancellationToken ct = default);
}

/// <summary>
/// Gifting a package (UC-011; AC-062, AC-063). The purchaser's selection is validated and priced by the cart (US-019), the gift
/// is stored with that selection and the accepted terms version, and it is sent to the recipient on the send date once paid.
/// </summary>
public sealed class GiftService : IGiftService, IApplicationService
{
    /// <summary>The fixed non-refundable term always shown with the admin's gift terms.</summary>
    public const string NonRefundableTerm = "Gifts are non-refundable once sent.";

    private readonly IGiftRepository _gifts;
    private readonly ICartService _cart;
    private readonly IPricingConfigService _pricing;
    private readonly ILocationService _locations;
    private readonly IGiftNotifier? _notifier;
    private readonly TimeProvider _time;

    public GiftService(IGiftRepository gifts, ICartService cart, IPricingConfigService pricing, ILocationService locations,
        IGiftNotifier? notifier = null, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(gifts);
        ArgumentNullException.ThrowIfNull(cart);
        ArgumentNullException.ThrowIfNull(pricing);
        ArgumentNullException.ThrowIfNull(locations);
        _gifts = gifts;
        _cart = cart;
        _pricing = pricing;
        _locations = locations;
        _notifier = notifier;
        _time = time ?? TimeProvider.System;
    }

    private DateOnly Today => DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime);

    public async Task<GiftTermsView> GetTermsAsync(CancellationToken ct = default)
    {
        var config = (await _pricing.GetAsync(null, ct)).Active;
        var areas = (await _locations.ListAllAsync(ct)).Where(l => l.Active)
            .Select(l => new GiftServiceArea(l.Name, l.PostalCodes.ToList())).ToList();
        var restrictions = new List<string>
        {
            "The recipient's home must be inside a SPARK service area when they choose their date.",
            "Service dates depend on crew capacity in the recipient's area.",
        };
        if (areas.Count > 0) restrictions.Add($"Current service areas: {string.Join(", ", areas.Select(a => a.Name))}.");
        return new GiftTermsView(config.Version, NonRefundableTerm, config.GiftTerms, restrictions, areas, Today, Today.AddDays(Gift.MaxSendDateDaysAhead));
    }

    public async Task<GiftResult> CreateAsync(Guid accountId, GiftSpec? spec, CancellationToken ct = default)
    {
        if (spec is null)
            return new GiftResult(GiftOutcome.Invalid, Errors: new Dictionary<string, string> { ["packageId"] = "Choose a package." });
        var errors = new Dictionary<string, string>(
            Gift.Validate(spec.RecipientEmail, spec.RecipientName, spec.Message, spec.SendDate, spec.TermsAccepted, Today));
        if (spec.Selection is null) errors["packageId"] = "Choose a package.";
        if (errors.Count > 0) return new GiftResult(GiftOutcome.Invalid, Errors: errors);

        var email = spec.RecipientEmail!.Trim();
        var label = string.IsNullOrWhiteSpace(spec.RecipientName) ? email : spec.RecipientName.Trim();
        var line = spec.Selection! with { HomeId = null, RecipientName = label[..Math.Min(label.Length, Domain.Cart.CartLine.MaxRecipientLength)] };
        var added = await _cart.AddAsync(accountId, line, null, ct);
        if (added.Outcome != CartOutcome.Ok || added.Cart is null || added.LineId is not { } lineId)
            return added.Outcome switch
            {
                CartOutcome.Invalid => new GiftResult(GiftOutcome.Invalid, Errors: added.Errors),
                CartOutcome.NotFound => new GiftResult(GiftOutcome.NotFound, Code: added.Code, Message: added.Message),
                _ => new GiftResult(GiftOutcome.Rejected, Code: added.Code, Message: added.Message),
            };

        var chosen = added.Cart.Groups.SelectMany(g => g.Lines).First(l => l.Id == lineId);
        var version = (await _pricing.GetAsync(null, ct)).Active.Version;
        var gift = Gift.Create(accountId, lineId, email, spec.RecipientName, spec.Message, spec.SendDate!.Value,
            chosen.PackageId, chosen.PackageName, chosen.Season, chosen.Year, chosen.Scope, chosen.TierId, chosen.Rooms,
            chosen.RoomTypes.Select(r => r.Id), chosen.Areas.Select(a => a.Id),
            chosen.AddOns.Select(a => new Domain.Cart.CartAddOn(a.AddOnId, a.Qty)), version, _time.GetUtcNow());
        try
        {
            await _gifts.AddAsync(gift, ct);
        }
        catch
        {
            // Do not leave a priced gift line in the cart without the gift behind it.
            await _cart.RemoveAsync(accountId, lineId, null, ct);
            throw;
        }
        return new GiftResult(GiftOutcome.Ok, gift, added.Cart);
    }

    public async Task<bool> MarkPaidAsync(Guid accountId, Guid cartLineId, CancellationToken ct = default)
    {
        if (await _gifts.FindByCartLineAsync(accountId, cartLineId, ct) is not { } gift) return false;
        gift.MarkPaid(_time.GetUtcNow());
        await _gifts.SaveAsync(gift, ct);
        return true;
    }

    public async Task<int> SendDueAsync(CancellationToken ct = default)
    {
        var sent = 0;
        foreach (var gift in await _gifts.ListScheduledAsync(Today, ct))
        {
            if (!gift.IsDue(Today)) continue;
            if (_notifier is not null && !await _notifier.SendAsync(gift, ct)) continue;
            gift.MarkSent(_time.GetUtcNow());
            await _gifts.SaveAsync(gift, ct);
            sent++;
        }
        return sent;
    }
}
