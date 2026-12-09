using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Spark.Application.AdminCatalog;
using Spark.Application.Cart;
using Spark.Application.Catalog;
using Spark.Application.Customers;
using Spark.Application.Packages;
using Spark.Application.Pricing;
using Spark.Domain.AdminCatalog;
using Spark.Domain.Assistant;
using Spark.Domain.Catalog;
using Spark.Domain.Packages;
using Spark.Domain.Plans;
using Spark.Domain.Pricing;

namespace Spark.Application.Assistant;

/// <summary>An add-on chosen in a selection: the add-on id used by the pricing engine and its quantity.</summary>
public sealed record AssistantAddOn(Guid AddOnId, string Name, int Qty);

/// <summary>
/// A package selection the assistant proposes or applies: part (scope), room count, tier and add-ons. It is priced only by the pricing engine,
/// so it is the same selection and the same price the configurator would show (AC-082). <c>Includes</c> is display text and is not stored.
/// </summary>
public sealed record AssistantSuggestion(
    Guid PackageId, string PackageName, string Collection, string Scope, Guid TierId, string Tier, int? Rooms,
    IReadOnlyList<Guid> RoomTypeIds, IReadOnlyList<AssistantAddOn> AddOns, long PriceMinor, IReadOnlyList<string> Includes);

/// <summary>What the customer asked the search tool for: collection, part, budget (minor units), room count, optional tier.</summary>
public sealed record AssistantQuery(string? Collection, string? Scope, long? BudgetMinor, int? Rooms, Guid? TierId);

/// <summary>The pricing engine's answer for a selection: the normalized selection with its price, or a reason it cannot be priced.</summary>
public sealed record AssistantPriced(bool Ok, AssistantSuggestion? Selection, string? Code, string? Message);

public sealed record AssistantNamed(Guid Id, string Name);

/// <summary>
/// The server-side tool allow-list the model may use (ADR-004): search_packages, get_package, price_package, tiers, add-ons and offers.
/// There is deliberately no payment, order, refund or price-override tool, and no tool changes the cart; the service does that after the instruction.
/// </summary>
public interface IAssistantTools
{
    /// <summary>search_packages: published, in-window packages that fit the request, priced, cheapest first.</summary>
    Task<IReadOnlyList<AssistantSuggestion>> SearchPackagesAsync(AssistantQuery query, CancellationToken ct = default);
    /// <summary>get_package: one package priced at its default selection, or null when it cannot be bought.</summary>
    Task<AssistantSuggestion?> GetPackageAsync(Guid packageId, CancellationToken ct = default);
    /// <summary>price_package: prices a selection with the shared pricing engine (rooms, room types and tier are completed as the configurator does).</summary>
    Task<AssistantPriced> PriceSelectionAsync(AssistantSuggestion selection, CancellationToken ct = default);
    Task<IReadOnlyList<AssistantNamed>> TiersAsync(CancellationToken ct = default);
    Task<IReadOnlyList<AssistantNamed>> AddOnsAsync(Guid packageId, CancellationToken ct = default);
    /// <summary>The discount offers this customer could use today, in plain words.</summary>
    Task<IReadOnlyList<string>> OffersAsync(CancellationToken ct = default);
}

/// <summary>What the model sees for one turn: the customer's redacted text, the suggestion awaiting a go-ahead and the line already in the cart.</summary>
public sealed record ChatModelInput(string Text, AssistantSuggestion? Pending, AssistantSuggestion? InCart);

public enum AssistantActionKind { AddToCart, EditCartLine }

/// <summary>A cart change the customer explicitly directed (AC-081).</summary>
public sealed record AssistantAction(AssistantActionKind Kind, AssistantSuggestion Selection);

/// <summary>The model's answer: text, an optional priced suggestion, and an optional directed cart action.</summary>
public sealed record ChatModelReply(string Text, AssistantSuggestion? Suggestion = null, AssistantAction? Action = null);

/// <summary>The chat model behind the assistant. The Azure OpenAI adapter (US-026) implements this; <see cref="RuleBasedChatModel"/> is the deterministic one.</summary>
public interface IChatModel
{
    Task<ChatModelReply> RespondAsync(ChatModelInput input, IAssistantTools tools, CancellationToken ct = default);
}

public enum AssistantOutcome { Ok, Invalid, NotFound, Unavailable }

/// <summary>One assistant reply as returned to the customer.</summary>
public sealed record AssistantReply(Guid MessageId, string Text, AssistantSuggestion? Suggestion, bool CartChanged, Guid? LineId, string? CheckoutPath);

public sealed record AssistantResult(
    AssistantOutcome Outcome, Guid? SessionId = null, string? Greeting = null, AssistantReply? Reply = null,
    IReadOnlyDictionary<string, string>? Errors = null, string? Code = null, string? Message = null);

public interface IAssistantChatRepository
{
    Task AddSessionAsync(AssistantSession session, CancellationToken ct = default);
    Task<AssistantSession?> FindSessionAsync(Guid accountId, Guid sessionId, CancellationToken ct = default);
    Task SaveTurnAsync(AssistantSession session, IReadOnlyList<AssistantMessage> messages, CancellationToken ct = default);
    Task<IReadOnlyList<AssistantMessage>> ListMessagesAsync(Guid sessionId, CancellationToken ct = default);
}

public interface IAssistantChatService
{
    Task<AssistantResult> StartAsync(Guid accountId, CancellationToken ct = default);
    Task<AssistantResult> SendAsync(Guid accountId, Guid sessionId, string? text, CancellationToken ct = default);
}

/// <summary>
/// The chat assistant (UC-015; AC-080..AC-082). The model only reads through <see cref="IAssistantTools"/>; this service is the only place the cart
/// changes, through the cart service (same validation, same pricing as the configurator), and only when the customer directed it.
/// </summary>
public sealed class AssistantChatService : IAssistantChatService, IApplicationService
{
    public const string Greeting = "Hi! Tell me your home, season and budget, and I will suggest a package.";
    public const string CheckoutPath = "/checkout";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly IAssistantChatRepository _repo;
    private readonly IChatModel _model;
    private readonly ICartService _cart;
    private readonly ICustomerProfileService _profiles;
    private readonly ISeasonService _seasons;
    private readonly IPackageRepository _packages;
    private readonly IQuoteCalculatorService _quotes;
    private readonly IDiscountRuleRepository _rules;
    private readonly ITierRepository _tiers;
    private readonly ICatalogItemRepository _items;
    private readonly TimeProvider _time;

    public AssistantChatService(IAssistantChatRepository repo, IChatModel model, ICartService cart, ICustomerProfileService profiles,
        ISeasonService seasons, IPackageRepository packages, IQuoteCalculatorService quotes, IDiscountRuleRepository rules,
        ITierRepository tiers, ICatalogItemRepository items, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(repo);
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(cart);
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(seasons);
        ArgumentNullException.ThrowIfNull(packages);
        ArgumentNullException.ThrowIfNull(quotes);
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(tiers);
        ArgumentNullException.ThrowIfNull(items);
        _repo = repo;
        _model = model;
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

    public async Task<AssistantResult> StartAsync(Guid accountId, CancellationToken ct = default)
    {
        var session = AssistantSession.Start(accountId, _time.GetUtcNow());
        await _repo.AddSessionAsync(session, ct);
        return new AssistantResult(AssistantOutcome.Ok, session.Id, Greeting);
    }

    public async Task<AssistantResult> SendAsync(Guid accountId, Guid sessionId, string? text, CancellationToken ct = default)
    {
        if (AssistantMessage.Validate(text) is { } problem)
            return new AssistantResult(AssistantOutcome.Invalid, Errors: new Dictionary<string, string> { ["text"] = problem });
        if (await _repo.FindSessionAsync(accountId, sessionId, ct) is not { } session)
            return new AssistantResult(AssistantOutcome.NotFound, Code: "NOT_FOUND", Message: "We could not find that conversation.");

        var now = _time.GetUtcNow();
        var redacted = AssistantMessage.Redact(text!.Trim());
        var tools = new Toolbox(this, accountId);
        var pending = Read(session.PendingSuggestionJson);
        var inCart = await LoadCartLineAsync(accountId, session, ct);

        ChatModelReply reply;
        try
        {
            reply = await _model.RespondAsync(new ChatModelInput(redacted, pending, inCart.Selection), tools, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new AssistantResult(AssistantOutcome.Unavailable, Code: "ASSISTANT_UNAVAILABLE", Message: "The assistant is unavailable right now.");
        }

        var textOut = reply.Text;
        var suggestion = reply.Suggestion;
        Guid? lineId = null;
        var changed = false;
        if (reply.Action is { } action)
        {
            var applied = await ApplyAsync(accountId, session, action, redacted, inCart, tools, ct);
            textOut = applied.Changed ? $"{reply.Text} {applied.Text}".Trim() : applied.Text;
            changed = applied.Changed;
            lineId = applied.LineId;
            suggestion = applied.Changed ? null : suggestion;
        }
        else if (suggestion is not null)
        {
            session.SetPending(Write(suggestion));
        }

        var stored = suggestion is null ? null : Write(suggestion);
        await _repo.SaveTurnAsync(session, [
            AssistantMessage.Create(session.Id, AssistantMessage.CustomerRole, redacted, null, now),
            AssistantMessage.Create(session.Id, AssistantMessage.AssistantRole, textOut, stored, now.AddTicks(1)),
        ], ct);
        return new AssistantResult(AssistantOutcome.Ok, session.Id,
            Reply: new AssistantReply(Guid.NewGuid(), textOut, suggestion, changed, lineId, changed ? CheckoutPath : null));
    }

    private sealed record Applied(bool Changed, string Text, Guid? LineId);

    private sealed record CartLineContext(AssistantSuggestion? Selection, Guid? HomeId, string? Recipient);

    private static string Write(AssistantSuggestion s) => JsonSerializer.Serialize(s with { Includes = [] }, Json);

    private static AssistantSuggestion? Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<AssistantSuggestion>(json, Json); }
        catch (JsonException) { return null; }
    }

    private async Task<CartLineContext> LoadCartLineAsync(Guid accountId, AssistantSession session, CancellationToken ct)
    {
        if (session.CartLineId is not { } id) return new CartLineContext(null, null, null);
        var cart = await _cart.GetAsync(accountId, null, ct);
        var line = cart.Cart?.Groups.SelectMany(g => g.Lines).FirstOrDefault(l => l.Id == id);
        if (line is null)
        {
            session.ClearCartLine();
            return new CartLineContext(null, null, null);
        }
        return new CartLineContext(new AssistantSuggestion(line.PackageId, line.PackageName, line.Season, line.Scope, line.TierId ?? Guid.Empty, line.Tier,
            line.Rooms, line.RoomTypes.Select(r => r.Id).ToList(), line.AddOns.Select(a => new AssistantAddOn(a.AddOnId, a.Name, a.Qty)).ToList(),
            line.PriceMinor, []), line.HomeId, line.Recipient);
    }

    /// <summary>Runs a directed cart action through the cart service, so the cart applies its own package, room and add-on rules (AC-081, AC-082).</summary>
    private async Task<Applied> ApplyAsync(Guid accountId, AssistantSession session, AssistantAction action, string text, CartLineContext inCart,
        Toolbox tools, CancellationToken ct)
    {
        var priced = await tools.PriceSelectionAsync(action.Selection, ct);
        if (!priced.Ok || priced.Selection is not { } sel) return new Applied(false, priced.Message ?? "I could not price that selection, so I did not change your cart.", null);

        Guid? homeId;
        string? recipient = null;
        if (action.Kind == AssistantActionKind.EditCartLine)
        {
            if (session.CartLineId is null || inCart.Selection is null)
                return new Applied(false, "There is no package from this chat in your cart to change yet.", null);
            homeId = inCart.HomeId;
            recipient = inCart.Recipient;
        }
        else
        {
            var homes = await _profiles.ListHomesAsync(accountId, ct);
            if (homes.Count == 0) return new Applied(false, "Add a home to your account first, then I can put this in your cart.", null);
            var lower = text.ToLowerInvariant();
            var named = homes.Where(h => !string.IsNullOrWhiteSpace(h.Nickname) && lower.Contains(h.Nickname!.ToLowerInvariant(), StringComparison.Ordinal)).ToList();
            if (named.Count == 1) homeId = named[0].Id;
            else if (homes.Count == 1) homeId = homes[0].Id;
            else return new Applied(false, $"Which home is this for? You have: {string.Join(", ", homes.Select(h => h.Nickname ?? h.Street))}. Tell me the name and I will add it.", null);
        }

        var spec = new CartLineSpec(sel.PackageId, sel.Scope, sel.TierId, sel.Rooms, sel.RoomTypeIds, [],
            sel.AddOns.Select(a => new QuoteAddOnRequest(a.AddOnId, a.Qty)).ToList(), homeId, recipient);
        var result = action.Kind == AssistantActionKind.EditCartLine
            ? await _cart.UpdateAsync(accountId, session.CartLineId!.Value, spec, null, ct)
            : await _cart.AddAsync(accountId, spec, null, ct);
        if (result.Outcome != CartOutcome.Ok)
        {
            var why = result.Message ?? (result.Errors is { Count: > 0 } e ? string.Join(" ", e.Values) : "The cart did not accept that.");
            return new Applied(false, $"{why} Your cart is unchanged.", null);
        }
        session.SetCartLine(result.LineId!.Value);
        return new Applied(true, $"It is in your cart ({Describe(sel)}, {Format(sel.PriceMinor)} before offers). Use checkout from your cart when you are ready.", result.LineId);
    }

    internal static string Format(long minor) => minor % 100 == 0
        ? "$" + (minor / 100).ToString("N0", CultureInfo.InvariantCulture)
        : "$" + (minor / 100m).ToString("N2", CultureInfo.InvariantCulture);

    internal static string ScopeText(string scope) => scope switch { "INTERIOR" => "interior only", "EXTERIOR" => "exterior only", _ => "interior and exterior" };

    internal static string Describe(AssistantSuggestion s)
    {
        var bits = new List<string> { s.PackageName, s.Tier, ScopeText(s.Scope) };
        if (s.Rooms is { } r) bits.Add($"{r} {(r == 1 ? "room" : "rooms")}");
        if (s.AddOns.Count > 0) bits.Add("add-ons: " + string.Join(", ", s.AddOns.Select(a => a.Qty > 1 ? $"{a.Name} x{a.Qty}" : a.Name)));
        return string.Join(", ", bits);
    }

    /// <summary>The tools handed to the model for one customer; everything goes through the same repositories and pricing engine the storefront uses.</summary>
    private sealed class Toolbox(AssistantChatService o, Guid accountId) : IAssistantTools
    {
        private readonly Dictionary<Guid, string> _itemNames = [];
        private Dictionary<Guid, string>? _rooms;
        private Dictionary<Guid, string>? _areas;

        public async Task<IReadOnlyList<AssistantNamed>> TiersAsync(CancellationToken ct = default) =>
            (await o._tiers.ListTiersAsync(ct)).OrderBy(t => t.SortOrder).Select(t => new AssistantNamed(t.Id, t.Name)).ToList();

        public async Task<IReadOnlyList<AssistantNamed>> AddOnsAsync(Guid packageId, CancellationToken ct = default)
        {
            var list = new List<AssistantNamed>();
            foreach (var a in await o._tiers.AddOnsAllowedForPackageAsync(packageId, ct))
                list.Add(new AssistantNamed(a.Id, (await o._items.FindAsync(a.CatalogItemId, ct))?.Name ?? "Add-on"));
            return list;
        }

        public async Task<IReadOnlyList<string>> OffersAsync(CancellationToken ct = default)
        {
            var today = DateOnly.FromDateTime(o._time.GetUtcNow().UtcDateTime);
            var prior = await o._rules.PriorOrderCountAsync(accountId, ct);
            var offers = new List<string>();
            foreach (var r in (await o._rules.ListAsync(ct)).Where(r => r.IsWithinValidity(today)).OrderBy(r => r.Priority))
            {
                var pct = r.Value.ToString("0.##", CultureInfo.InvariantCulture);
                switch (r.Type)
                {
                    case DiscountType.FirstTime when prior == 0: offers.Add($"{r.Name}: {pct}% off your first order"); break;
                    case DiscountType.FirstTime: break;
                    case DiscountType.MultiSeason: offers.Add($"{r.Name}: {pct}% off when your cart covers {r.MinCount} or more seasons"); break;
                    case DiscountType.MultiYear: offers.Add($"{r.Name}: {pct}% off when your cart covers {r.MinCount} or more years"); break;
                    case DiscountType.MultiHome: offers.Add($"{r.Name}: {pct}% off when your cart covers {r.MinCount} or more homes"); break;
                    default: offers.Add($"{r.Name}: {pct}% off"); break;
                }
            }
            return offers;
        }

        public async Task<AssistantSuggestion?> GetPackageAsync(Guid packageId, CancellationToken ct = default)
        {
            var package = await o._packages.FindAsync(packageId, ct);
            if (package is null || !package.IsOrderable || !await IsOpenAsync(package, ct)) return null;
            var priced = await PriceSelectionAsync(Blank(package, "BOTH", null, null), ct);
            return priced.Ok ? priced.Selection : null;
        }

        public async Task<IReadOnlyList<AssistantSuggestion>> SearchPackagesAsync(AssistantQuery query, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(query);
            var scope = query.Scope is "INTERIOR" or "EXTERIOR" ? query.Scope : "BOTH";
            var hits = new List<AssistantSuggestion>();
            foreach (var package in await o._packages.ListPublishedAsync(ct))
            {
                if (!string.IsNullOrWhiteSpace(query.Collection) && !string.Equals(package.Collection, query.Collection, StringComparison.OrdinalIgnoreCase)) continue;
                if (!await IsOpenAsync(package, ct)) continue;
                int? rooms = scope == "EXTERIOR" ? null : Math.Max(query.Rooms ?? package.DefaultRooms, package.DefaultRooms);
                if (rooms > package.MaxRooms) continue;
                var priced = await PriceSelectionAsync(Blank(package, scope, query.TierId, rooms), ct);
                if (priced.Ok && priced.Selection is { } s) hits.Add(s);
            }
            return hits.OrderBy(h => h.PriceMinor).ThenBy(h => h.PackageName, StringComparer.Ordinal).ToList();
        }

        public async Task<AssistantPriced> PriceSelectionAsync(AssistantSuggestion selection, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(selection);
            var package = await o._packages.FindAsync(selection.PackageId, ct);
            if (package is null || !package.IsOrderable)
                return new AssistantPriced(false, null, QuoteCalculator.PackageNotAvailable, "That package is not available, so I cannot price it.");
            if (PackageSelection.ParseScope(selection.Scope) is not { } parsed)
                return new AssistantPriced(false, null, QuoteCalculator.PartRequired, "Choose at least one part: interior, exterior or both.");
            var scope = parsed.ToString().ToUpperInvariant();

            int? rooms = null;
            var roomTypes = new List<Guid>();
            if (scope != "EXTERIOR")
            {
                rooms = selection.Rooms ?? package.DefaultRooms;
                var allowed = package.Part(PackagePartKind.Interior).Scopes.Select(s => s.RefId).ToList();
                roomTypes.AddRange(selection.RoomTypeIds.Where(allowed.Contains).Take(rooms.Value));
                for (var i = 0; allowed.Count > 0 && roomTypes.Count < rooms; i++) roomTypes.Add(allowed[i % allowed.Count]);
            }

            var addOns = selection.AddOns.Where(a => a.Qty > 0).Select(a => new QuoteAddOnRequest(a.AddOnId, a.Qty)).ToList();
            var quote = await o._quotes.QuoteAsync(accountId, new QuoteRequest([new QuoteLineRequest(
                package.Id, scope, selection.TierId == Guid.Empty ? null : selection.TierId, rooms, roomTypes, [], addOns)]), ct);
            if (quote.Outcome != QuoteOutcome.Ok || quote.Lines is not { Count: 1 } lines)
            {
                var msg = quote.Message ?? (quote.Errors is { Count: > 0 } e ? string.Join(" ", e.Values) : "That selection cannot be priced.");
                return new AssistantPriced(false, null, quote.Code, msg);
            }
            var line = lines[0];
            var named = await AddOnsAsync(package.Id, ct);
            return new AssistantPriced(true, new AssistantSuggestion(package.Id, package.Name, package.Collection, scope, line.TierId, line.Tier,
                scope == "EXTERIOR" ? null : line.Interior?.Rooms, roomTypes,
                line.AddOns.Select(a => new AssistantAddOn(a.AddOnId, named.FirstOrDefault(n => n.Id == a.AddOnId)?.Name ?? a.Name, a.Qty)).ToList(),
                line.Subtotal, await IncludesAsync(package, line.TierId, scope, ct)), null, null);
        }

        private static AssistantSuggestion Blank(Package p, string scope, Guid? tierId, int? rooms) =>
            new(p.Id, p.Name, p.Collection, scope, tierId ?? Guid.Empty, "", rooms, [], [], 0, []);

        private async Task<bool> IsOpenAsync(Package package, CancellationToken ct)
        {
            var window = (await o._seasons.StorefrontAsync(ct)).FirstOrDefault(v => v.Season.Id == package.SeasonWindowId);
            return window is not null && window.Season.Collection == package.Collection && window.Availability == SeasonAvailability.Open;
        }

        /// <summary>What each chosen part includes at the tier: the room types or areas and the items with their quantities.</summary>
        private async Task<IReadOnlyList<string>> IncludesAsync(Package package, Guid tierId, string scope, CancellationToken ct)
        {
            _rooms ??= (await o._tiers.ListRoomTypesAsync(AreaKind.Interior, ct)).ToDictionary(r => r.Id, r => r.Name);
            _areas ??= (await o._tiers.ListRoomTypesAsync(AreaKind.Exterior, ct)).ToDictionary(r => r.Id, r => r.Name);
            var lines = new List<string>();
            foreach (var (kind, label, names) in new[] { (PackagePartKind.Interior, "Interior", _rooms), (PackagePartKind.Exterior, "Exterior", _areas) })
            {
                if (scope == "INTERIOR" && kind == PackagePartKind.Exterior || scope == "EXTERIOR" && kind == PackagePartKind.Interior) continue;
                var part = package.Part(kind);
                var places = string.Join(", ", part.Scopes.Select(s => names.GetValueOrDefault(s.RefId, kind == PackagePartKind.Interior ? "Room" : "Area")).Distinct());
                var items = new List<string>();
                foreach (var item in part.Scopes.SelectMany(s => s.Items).Where(i => i.TierId == tierId).Take(5))
                {
                    if (!_itemNames.TryGetValue(item.CatalogItemId, out var name))
                        _itemNames[item.CatalogItemId] = name = (await o._items.FindAsync(item.CatalogItemId, ct))?.Name ?? "Seasonal item";
                    items.Add(item.Quantity > 1 ? $"{item.Quantity} x {name}" : name);
                }
                var head = kind == PackagePartKind.Interior ? $"{label}: {package.DefaultRooms} rooms included" : $"{label}: base areas";
                lines.Add($"{head}{(places.Length > 0 ? $" ({places})" : "")}{(items.Count > 0 ? $"; items: {string.Join(", ", items)}" : "")}");
            }
            return lines;
        }
    }
}

/// <summary>
/// A deterministic, rule-based stand-in for the language model. It reads the customer's everyday words (season, part, rooms, budget, tier, add-ons),
/// recommends from the live catalog only through the tools, and proposes a cart action only when the customer says to add or change something.
/// </summary>
public sealed class RuleBasedChatModel : IChatModel, IApplicationService
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMilliseconds(200);
    private static readonly Regex Directive = new(@"\b(make|change|switch|set|update|use|upgrade|downgrade|instead|only|add|remove|drop|without|bump|increase|reduce|swap)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled, Timeout);
    private static readonly Regex AddIntent = new(@"\b(add|put|place)\b.*\b(it|that|this|them|package|suggestion|cart)\b|\b(yes|yep|yeah|sure|ok|okay)\b.*\b(add|cart)\b|\bgo ahead\b|\bi'?ll take it\b|\bbook it\b", RegexOptions.IgnoreCase | RegexOptions.Compiled, Timeout);
    private static readonly Regex Rooms = new(@"(\d{1,2})\s*(?:-\s*)?(?:bed\s*)?rooms?\b|(\d{1,2})\s*(?:-\s*)?bed(?:room)?s?\b", RegexOptions.IgnoreCase | RegexOptions.Compiled, Timeout);
    private static readonly Regex Budget = new(@"\$\s?(\d[\d,]*(?:\.\d{1,2})?)|(?:budget|around|about|under|below|up to|max(?:imum)?)\s+(?:of\s+)?\$?\s?(\d[\d,]{2,})", RegexOptions.IgnoreCase | RegexOptions.Compiled, Timeout);

    public async Task<ChatModelReply> RespondAsync(ChatModelInput input, IAssistantTools tools, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(tools);
        var text = input.Text.ToLowerInvariant();
        var basis = input.Pending ?? input.InCart;

        if (basis is not null && Directive.IsMatch(text) && await ChangeAsync(basis, text, tools, ct) is { } change)
        {
            if (change.Selection is not { } changed)
                return new ChatModelReply($"{change.Error} Nothing was changed.");
            if (input.Pending is null)
                return new ChatModelReply($"Changing your cart line to {AssistantChatService.Describe(changed)}.", null, new AssistantAction(AssistantActionKind.EditCartLine, changed));
            return new ChatModelReply($"Updated suggestion: {AssistantChatService.Describe(changed)} is {AssistantChatService.Format(changed.PriceMinor)}. Want me to add it to your cart?", changed);
        }
        if (AddIntent.IsMatch(text))
        {
            return input.Pending is { } p
                ? new ChatModelReply($"Adding {AssistantChatService.Describe(p)} to your cart.", null, new AssistantAction(AssistantActionKind.AddToCart, p))
                : new ChatModelReply("I do not have a suggestion to add yet. Tell me the season, the parts of your home and your budget, and I will suggest one.");
        }
        return await RecommendAsync(text, tools, ct);
    }

    private static async Task<ChatModelReply> RecommendAsync(string text, IAssistantTools tools, CancellationToken ct)
    {
        var collection = text switch
        {
            _ when text.Contains("christmas", StringComparison.Ordinal) || text.Contains("holiday", StringComparison.Ordinal) || text.Contains("xmas", StringComparison.Ordinal) => "Christmas",
            _ when text.Contains("spring", StringComparison.Ordinal) => "Spring",
            _ when text.Contains("summer", StringComparison.Ordinal) => "Summer",
            _ when text.Contains("fall", StringComparison.Ordinal) || text.Contains("autumn", StringComparison.Ordinal) => "Fall",
            _ => null,
        };
        var interior = Regex.IsMatch(text, @"interior|inside|indoor|bedroom|living|kitchen|\brooms?\b", RegexOptions.None, Timeout);
        var exterior = Regex.IsMatch(text, @"exterior|outside|outdoor|porch|yard|front door|entry|garden", RegexOptions.None, Timeout);
        var only = text.Contains("only", StringComparison.Ordinal);
        var scope = only && interior && !exterior ? "INTERIOR" : only && exterior && !interior ? "EXTERIOR" : "BOTH";
        var rooms = Rooms.Match(text) is { Success: true } m ? int.Parse(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value, CultureInfo.InvariantCulture) : (int?)null;
        long? budget = null;
        if (Budget.Match(text) is { Success: true } b && decimal.TryParse((b.Groups[1].Success ? b.Groups[1].Value : b.Groups[2].Value).Replace(",", ""), NumberStyles.Number, CultureInfo.InvariantCulture, out var dollars))
            budget = (long)(dollars * 100);

        var hits = await tools.SearchPackagesAsync(new AssistantQuery(collection, scope, budget, rooms, null), ct);
        if (hits.Count == 0)
            return new ChatModelReply($"I could not find a published {collection ?? "seasonal"} package open for booking that fits that. Try another season or part, or talk to our team.");

        var within = budget is null ? hits : hits.Where(h => h.PriceMinor <= budget).ToList();
        var top = within.Count > 0 ? within[^1] : hits[0];
        var others = hits.Where(h => h.PackageId != top.PackageId).Take(2).ToList();
        var offers = await tools.OffersAsync(ct);

        var sb = new System.Text.StringBuilder();
        sb.Append(within.Count == 0 && budget is not null ? $"Nothing fits {AssistantChatService.Format(budget.Value)} exactly; the closest is " : "I suggest ");
        sb.Append($"{top.PackageName}, {top.Tier}, {AssistantChatService.ScopeText(top.Scope)}, at {AssistantChatService.Format(top.PriceMinor)}");
        sb.Append(top.Rooms is { } r ? $" for {r} rooms. " : ". ");
        sb.Append(string.Join(". ", top.Includes)).Append(". ");
        sb.Append("The price is the package price for your parts and rooms; extra rooms and add-ons are priced on top. ");
        sb.Append(offers.Count > 0 ? $"Offers you may be eligible for: {string.Join("; ", offers)}. " : "There are no discount offers running right now. ");
        if (others.Count > 0) sb.Append($"Other options: {string.Join("; ", others.Select(h => $"{h.PackageName} ({AssistantChatService.Format(h.PriceMinor)})"))}. ");
        sb.Append("Want me to add it to your cart?");
        return new ChatModelReply(sb.ToString(), top);
    }

    /// <summary>Applies the changes found in the message to <paramref name="basis"/> and prices the result; null when nothing in it changes the selection.</summary>
    private static async Task<Change?> ChangeAsync(AssistantSuggestion basis, string text, IAssistantTools tools, CancellationToken ct)
    {
        var scope = basis.Scope;
        if (Regex.IsMatch(text, @"interior\s+(and|\+|&)\s+exterior|exterior\s+(and|\+|&)\s+interior|\bboth\b", RegexOptions.None, Timeout)) scope = "BOTH";
        else if (Regex.IsMatch(text, @"(interior|inside|indoor)s?\s+only|only\s+(the\s+)?(interior|inside|indoor)", RegexOptions.None, Timeout)) scope = "INTERIOR";
        else if (Regex.IsMatch(text, @"(exterior|outside|outdoor)s?\s+only|only\s+(the\s+)?(exterior|outside|outdoor)", RegexOptions.None, Timeout)) scope = "EXTERIOR";

        var tierId = basis.TierId;
        foreach (var t in await tools.TiersAsync(ct))
            if (Regex.IsMatch(text, $@"\b{Regex.Escape(t.Name.ToLowerInvariant())}\b", RegexOptions.None, Timeout)) tierId = t.Id;

        var rooms = basis.Rooms;
        if (Rooms.Match(text) is { Success: true } m) rooms = int.Parse(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value, CultureInfo.InvariantCulture);

        var addOns = basis.AddOns.ToList();
        var removing = Regex.IsMatch(text, @"\b(remove|drop|without|delete)\b", RegexOptions.None, Timeout);
        foreach (var a in await tools.AddOnsAsync(basis.PackageId, ct))
        {
            var name = a.Name.ToLowerInvariant();
            var stem = name.EndsWith('s') ? name[..^1] : name;
            var hit = Regex.Match(text, $@"(?:(\d{{1,2}})\s*(?:x\s*)?)?(?:extra\s+)?\b{Regex.Escape(stem)}s?\b", RegexOptions.None, Timeout);
            if (!hit.Success) continue;
            addOns.RemoveAll(x => x.AddOnId == a.Id);
            if (!removing) addOns.Add(new AssistantAddOn(a.Id, a.Name, hit.Groups[1].Success ? int.Parse(hit.Groups[1].Value, CultureInfo.InvariantCulture) : 1));
        }

        var sameAddOns = addOns.OrderBy(x => x.AddOnId).SequenceEqual(basis.AddOns.OrderBy(x => x.AddOnId));
        if (scope == basis.Scope && tierId == basis.TierId && rooms == basis.Rooms && sameAddOns) return null;

        var priced = await tools.PriceSelectionAsync(basis with { Scope = scope, TierId = tierId, Rooms = scope == "EXTERIOR" ? null : rooms ?? basis.Rooms, AddOns = addOns }, ct);
        return new Change(priced.Ok ? priced.Selection : null, priced.Message ?? "That change cannot be priced.");
    }

    private sealed record Change(AssistantSuggestion? Selection, string Error);
}
