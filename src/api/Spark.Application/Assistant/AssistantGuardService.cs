using System.Text;
using System.Text.Json;
using Spark.Application.Authorization;
using Spark.Application.Cart;
using Spark.Application.Customers;
using Spark.Application.Locations;
using Spark.Domain.Assistant;
using Spark.Domain.Authorization;

namespace Spark.Application.Assistant;

/// <summary>
/// The guard around whatever model answers (UC-015, UC-016). It is the <see cref="IChatModel"/> the assistant uses: it answers card data, payment issues,
/// custom quotes and requests for a person itself without calling the model, answers "buy" with the final cart and the normal checkout link (never an
/// order), and otherwise delegates to the Azure OpenAI adapter when it is configured, or to the deterministic model.
/// </summary>
public sealed class GuardedChatModel : IChatModel, IApplicationService
{
    private static readonly Lazy<HttpClient> Shared = new(() => new HttpClient { Timeout = TimeSpan.FromSeconds(15) });
    private readonly IChatModel _inner;

    public GuardedChatModel() : this(BuildDefault()) { }

    private GuardedChatModel(IChatModel inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        _inner = inner;
    }

    /// <summary>A guard around a specific inner model (tests, or a different provider). A factory, not a public constructor, so the container never tries to inject the model into itself.</summary>
    public static GuardedChatModel Around(IChatModel inner) => new(inner);

    private static IChatModel BuildDefault()
    {
        var options = AzureOpenAiOptions.FromEnvironment();
        var rules = new RuleBasedChatModel();
        return options.IsConfigured ? new AzureOpenAiChatModel(rules, new AzureOpenAiChatCompletionClient(Shared.Value, options)) : rules;
    }

    public async Task<ChatModelReply> RespondAsync(ChatModelInput input, IAssistantTools tools, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(tools);

        if (AssistantGuard.ContainsCardData(input.Text)) return new ChatModelReply(AssistantGuard.CardWarning);
        if (AssistantGuard.ClassifyHandoff(input.Text) is { } reason) return new ChatModelReply(AssistantGuard.HandoffReply(reason));
        if (AssistantGuard.IsBuyIntent(input.Text)) return FinalCart(input);

        var reply = await _inner.RespondAsync(input, tools, ct);
        return reply.Suggestion is null && reply.Action is null && reply.Text.Contains("could not find", StringComparison.OrdinalIgnoreCase)
            ? reply with { Text = $"{reply.Text} {AssistantGuard.HandoffReply(HandoffReason.Unresolved)}" }
            : reply;
    }

    private static ChatModelReply FinalCart(ChatModelInput input)
    {
        const string NoOrder = "I cannot place orders or take payment; you pay on the secure checkout page.";
        if (input.InCart is { } line)
            return new ChatModelReply($"Here is your final cart from this chat: {AssistantChatService.Describe(line)}, {AssistantChatService.Format(line.PriceMinor)} before offers. {NoOrder} Check out securely: {AssistantGuard.CheckoutPath}");
        if (input.Pending is { } pending)
            return new ChatModelReply($"This is what would be in your cart: {AssistantChatService.Describe(pending)}, {AssistantChatService.Format(pending.PriceMinor)} before offers. It is not in your cart yet; say add it to my cart first. {NoOrder} Then check out securely: {AssistantGuard.CheckoutPath}", pending);
        return new ChatModelReply($"There is nothing from this chat in your cart yet. Tell me the season, the parts of your home and your budget and I will suggest a package. {NoOrder}");
    }
}

public enum GuardOutcome { Ok, Invalid, NotFound }

public sealed record GuardResult<T>(GuardOutcome Outcome, T? Value = default, IReadOnlyDictionary<string, string>? Errors = null, string? Message = null);

/// <summary>The assistant's current selection for the cart-edit screen (SCR-033): a pending suggestion or the line already in the cart; nothing is ever ordered here.</summary>
public sealed record AssistantCartSummary(AssistantSuggestion? Suggestion, bool InCart, Guid? LineId, string CheckoutPath);

/// <summary>What the customer sees before and after sending a hand-off (SCR-034).</summary>
public sealed record HandoffView(string Reference, string Reason, string ReasonLabel, string Summary, string? LocationName, string Email, bool Sent, string Message);

public sealed record HandoffQueueItem(Guid Id, string Reference, string Customer, string Reason, string ReasonLabel, string Summary, string? LocationName, DateTimeOffset CreatedUtc);

public sealed record HandoffQueueView(string Scope, bool LocationScoped, IReadOnlyList<HandoffQueueItem> Items);

public interface IAssistantGuardRepository
{
    Task AddHandoffAsync(AssistantHandoff handoff, CancellationToken ct = default);
    Task<AssistantHandoff?> FindOpenBySessionAsync(Guid accountId, Guid sessionId, CancellationToken ct = default);
    Task<AssistantSession?> LatestSessionAsync(Guid accountId, CancellationToken ct = default);
    /// <summary>Open hand-offs, oldest first; <paramref name="locationIds"/> null means every location.</summary>
    Task<IReadOnlyList<AssistantHandoff>> ListOpenAsync(IReadOnlyCollection<Guid>? locationIds, CancellationToken ct = default);
}

public interface IAssistantGuardService
{
    Task<GuardResult<AssistantCartSummary>> CartSummaryAsync(Guid accountId, Guid sessionId, CancellationToken ct = default);
    Task<GuardResult<HandoffView>> PreviewHandoffAsync(Guid accountId, Guid? sessionId, CancellationToken ct = default);
    Task<GuardResult<HandoffView>> HandoffAsync(Guid accountId, Guid? sessionId, string? note, CancellationToken ct = default);
    Task<GuardResult<HandoffQueueView>> ListQueueAsync(StaffPrincipal staff, Guid? locationId, CancellationToken ct = default);
}

/// <summary>Cart summary, staff hand-off and the staff queue for the assistant (AC-083, AC-085). Customers see only their own sessions; staff only their locations.</summary>
public sealed class AssistantGuardService : IAssistantGuardService, IApplicationService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private const int SummaryMessages = 6;
    private const int SummaryTextLength = 220;

    private readonly IAssistantGuardRepository _repo;
    private readonly IAssistantChatRepository _chats;
    private readonly ICartService _cart;
    private readonly ICustomerProfileService _profiles;
    private readonly ILocationRepository _locations;
    private readonly ILocationService _areas;
    private readonly TimeProvider _time;

    public AssistantGuardService(IAssistantGuardRepository repo, IAssistantChatRepository chats, ICartService cart, ICustomerProfileService profiles,
        ILocationRepository locations, ILocationService areas, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(repo);
        ArgumentNullException.ThrowIfNull(chats);
        ArgumentNullException.ThrowIfNull(cart);
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(locations);
        ArgumentNullException.ThrowIfNull(areas);
        _repo = repo;
        _chats = chats;
        _cart = cart;
        _profiles = profiles;
        _locations = locations;
        _areas = areas;
        _time = time ?? TimeProvider.System;
    }

    public async Task<GuardResult<AssistantCartSummary>> CartSummaryAsync(Guid accountId, Guid sessionId, CancellationToken ct = default)
    {
        if (await _chats.FindSessionAsync(accountId, sessionId, ct) is not { } session) return NotFound<AssistantCartSummary>();
        var pending = Read(session.PendingSuggestionJson);
        if (pending is not null) return Ok(new AssistantCartSummary(pending, false, null, AssistantGuard.CheckoutPath));
        if (session.CartLineId is { } id)
        {
            var cart = await _cart.GetAsync(accountId, null, ct);
            if (cart.Cart?.Groups.SelectMany(g => g.Lines).FirstOrDefault(l => l.Id == id) is { } line)
            {
                var selection = new AssistantSuggestion(line.PackageId, line.PackageName, line.Season, line.Scope, line.TierId ?? Guid.Empty, line.Tier, line.Rooms,
                    line.RoomTypes.Select(r => r.Id).ToList(), line.AddOns.Select(a => new AssistantAddOn(a.AddOnId, a.Name, a.Qty)).ToList(), line.PriceMinor, []);
                return Ok(new AssistantCartSummary(selection, true, id, AssistantGuard.CheckoutPath));
            }
        }
        return Ok(new AssistantCartSummary(null, false, null, AssistantGuard.CheckoutPath));
    }

    public async Task<GuardResult<HandoffView>> PreviewHandoffAsync(Guid accountId, Guid? sessionId, CancellationToken ct = default)
    {
        var built = await BuildAsync(accountId, sessionId, ct);
        return built.Failure ?? Ok(ToView(built.Draft!, built.Email, false, "Review the summary, then send it to our team."));
    }

    public async Task<GuardResult<HandoffView>> HandoffAsync(Guid accountId, Guid? sessionId, string? note, CancellationToken ct = default)
    {
        if (AssistantHandoff.ValidateNote(note) is { } problem)
            return new GuardResult<HandoffView>(GuardOutcome.Invalid, Errors: new Dictionary<string, string> { ["note"] = problem });
        var built = await BuildAsync(accountId, sessionId, ct);
        if (built.Failure is not null) return built.Failure;

        if (built.SessionId is { } sid && await _repo.FindOpenBySessionAsync(accountId, sid, ct) is { } existing)
            return Ok(ToView(existing, built.Email, true, SentMessage(existing)));

        var draft = built.Draft!;
        var handoff = AssistantHandoff.Create(accountId, built.SessionId, draft.CustomerName, draft.LocationId, draft.LocationName,
            draft.Reason, draft.Summary, note, _time.GetUtcNow());
        await _repo.AddHandoffAsync(handoff, ct);
        return Ok(ToView(handoff, built.Email, true, SentMessage(handoff)));
    }

    public async Task<GuardResult<HandoffQueueView>> ListQueueAsync(StaffPrincipal staff, Guid? locationId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(staff);
        var all = StaffPolicy.Allows(staff.Role, StaffPermission.ViewAllLocations);
        if (locationId is { } wanted && !all && !staff.LocationIds.Contains(wanted))
            return new GuardResult<HandoffQueueView>(GuardOutcome.NotFound, Message: "We could not find that location.");

        IReadOnlyCollection<Guid>? scope = locationId is { } one ? [one] : all ? null : staff.LocationIds;
        var rows = await _repo.ListOpenAsync(scope, ct);
        var names = (await _locations.ListAsync(ct)).ToDictionary(l => l.Id, l => l.Name);
        var label = locationId is { } l1 ? names.GetValueOrDefault(l1) ?? "Location"
            : all ? "All locations"
            : staff.LocationIds.Count == 1 ? names.GetValueOrDefault(staff.LocationIds[0]) ?? "My location" : "My locations";
        var items = rows.Select(h => new HandoffQueueItem(h.Id, h.Reference, h.CustomerName, h.Reason, AssistantGuard.Label(h.Reason), h.Summary, h.LocationName, h.CreatedUtc)).ToList();
        return Ok(new HandoffQueueView(label, !all || locationId is not null, items));
    }

    private sealed record Built(GuardResult<HandoffView>? Failure, Draft? Draft, Guid? SessionId, string Email);

    private sealed record Draft(string CustomerName, Guid? LocationId, string? LocationName, HandoffReason Reason, string Summary);

    private async Task<Built> BuildAsync(Guid accountId, Guid? sessionId, CancellationToken ct)
    {
        AssistantSession? session = null;
        if (sessionId is { } id)
        {
            session = await _chats.FindSessionAsync(accountId, id, ct);
            if (session is null) return new Built(NotFound<HandoffView>(), null, null, "");
        }
        else
        {
            session = await _repo.LatestSessionAsync(accountId, ct);
        }

        var customerMessages = session is null
            ? []
            : (await _chats.ListMessagesAsync(session.Id, ct)).Where(m => m.Role == AssistantMessage.CustomerRole).ToList();
        var reason = customerMessages.AsEnumerable().Reverse().Select(m => AssistantGuard.ClassifyHandoff(m.Text)).FirstOrDefault(r => r is not null) ?? HandoffReason.Unresolved;

        var profile = await _profiles.GetProfileAsync(accountId, ct);
        Guid? locationId = null;
        string? locationName = null;
        foreach (var home in await _profiles.ListHomesAsync(accountId, ct))
        {
            var found = home.LocationId ?? (await _areas.CheckServiceAreaAsync(home.Zip, ct)).LocationId;
            if (found is not { } lid) continue;
            locationId = lid;
            locationName = (await _locations.FindAsync(lid, ct))?.Name;
            break;
        }

        return new Built(null, new Draft(profile.Name, locationId, locationName, reason, Summarize(reason, customerMessages)), session?.Id, profile.Email);
    }

    /// <summary>The staff summary: the reason and the customer's latest messages, already redacted when stored (AC-084).</summary>
    private static string Summarize(HandoffReason reason, IReadOnlyList<AssistantMessage> customerMessages)
    {
        var sb = new StringBuilder(AssistantGuard.Label(AssistantGuard.Code(reason))).Append(". ");
        if (customerMessages.Count == 0) return sb.Append("The customer asked to talk to a person before describing a request.").ToString();
        sb.Append("Customer said: ");
        sb.Append(string.Join(" | ", customerMessages.TakeLast(SummaryMessages).Select(m => m.Text.Length > SummaryTextLength ? m.Text[..SummaryTextLength] + "..." : m.Text)));
        return sb.ToString();
    }

    private static string SentMessage(AssistantHandoff h) =>
        $"Sent. Reference {h.Reference} is in the {(string.IsNullOrWhiteSpace(h.LocationName) ? "customer care" : h.LocationName)} queue. A team member will reply by email within 1 business day.";

    private static HandoffView ToView(Draft d, string email, bool sent, string message) =>
        new("", AssistantGuard.Code(d.Reason), AssistantGuard.Label(AssistantGuard.Code(d.Reason)), d.Summary, d.LocationName, email, sent, message);

    private static HandoffView ToView(AssistantHandoff h, string email, bool sent, string message) =>
        new(h.Reference, h.Reason, AssistantGuard.Label(h.Reason), h.Summary, h.LocationName, email, sent, message);

    private static AssistantSuggestion? Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<AssistantSuggestion>(json, Json); }
        catch (JsonException) { return null; }
    }

    private static GuardResult<T> Ok<T>(T value) => new(GuardOutcome.Ok, value);

    private static GuardResult<T> NotFound<T>() => new(GuardOutcome.NotFound, Message: "We could not find that conversation.");
}
