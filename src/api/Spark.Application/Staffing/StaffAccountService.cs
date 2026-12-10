using System.Security.Cryptography;
using Spark.Application.AdminPricing;
using Spark.Application.Authorization;
using Spark.Application.Identity;
using Spark.Application.Locations;
using Spark.Domain.Audit;
using Spark.Domain.Authorization;
using Spark.Domain.Locations;
using Spark.Domain.Orders;
using Spark.Domain.Staffing;

namespace Spark.Application.Staffing;

public enum StaffOutcome { Ok, Invalid, NotFound, Forbidden, Conflict }

public sealed record StaffResult<T>(StaffOutcome Outcome, T? Value = default, IReadOnlyDictionary<string, string>? Errors = null, string? Message = null);

public sealed record LocationRef(Guid Id, string Name);

/// <summary>A staff member of a location as the staff list shows them.</summary>
public sealed record StaffAccountView(Guid Id, string Name, string Email, string Role, string RoleLabel, bool Active, IReadOnlyList<LocationRef> Locations, bool CanDeactivate);

public sealed record StaffListView(IReadOnlyList<LocationRef> Scope, IReadOnlyList<StaffAccountView> Items);

public sealed record CreateStaffInput(string? Name, string? Email, string? Role, Guid? LocationId);

/// <summary>The created account and its one-time temporary password (never stored in clear, never logged).</summary>
public sealed record CreatedStaffView(StaffAccountView Account, string TemporaryPassword);

/// <summary>A change or cancellation request in the staff queue.</summary>
public sealed record ChangeReviewItem(
    Guid Id, string Number, Guid OrderId, string OrderNumber, string CustomerName, string Type, string Status, string Reason, DateOnly? RequestedDate,
    DateTimeOffset CreatedUtc, Guid? LocationId, string? LocationName, string? DecisionReason, DateTimeOffset? DecidedUtc, bool RefundPending);

public sealed record ChangeReviewList(IReadOnlyList<LocationRef> Scope, IReadOnlyList<ChangeReviewItem> Items);

public sealed record DecideInput(string? Decision, string? Reason);

/// <summary>The decision as saved. <c>RefundCreated</c> is always false: approving a cancellation never refunds (AC-108).</summary>
public sealed record DecisionView(ChangeReviewItem Request, Guid AuditEntryId, bool CustomerEmailed, bool RefundCreated);

public sealed record RefundFlagView(bool RefundPending, string? RequestNumber);

/// <summary>A request with its order and customer, as the staff review reads it. <c>HasRefund</c> is whether any refund exists on the order.</summary>
public sealed record RequestSource(ChangeRequest Request, ChangeRequestDecision? Decision, string OrderNumber, string CustomerName, string? CustomerEmail, bool HasRefund);

/// <summary>The email to the customer after a decision. It never carries payment data.</summary>
public sealed record ChangeDecisionMessage(string ToEmail, string CustomerName, string RequestNumber, string OrderNumber, string Type, bool Approved, string Reason);

/// <summary>Port that emails the customer the outcome. Returns false when it could not be sent.</summary>
public interface IChangeDecisionNotifier
{
    Task<bool> SendAsync(ChangeDecisionMessage message, CancellationToken ct = default);
}

public interface IStaffAccountRepository
{
    /// <summary>All staff accounts that belong to a location (Central Admins are not listed).</summary>
    Task<IReadOnlyList<StaffUser>> ListLocationStaffAsync(CancellationToken ct = default);
    Task<StaffUser?> FindStaffAsync(Guid id, CancellationToken ct = default);
    Task<bool> EmailExistsAsync(string normalizedEmail, CancellationToken ct = default);
    /// <summary>Saves the new account and its audit event together.</summary>
    Task AddStaffAsync(StaffUser user, StaffAccountEvent auditEvent, CancellationToken ct = default);
    /// <summary>Saves the deactivated account and its audit event together.</summary>
    Task SaveDeactivatedAsync(StaffUser user, StaffAccountEvent auditEvent, CancellationToken ct = default);
    /// <summary>Requests of the given locations, or of every location when null.</summary>
    Task<IReadOnlyList<RequestSource>> ListRequestsAsync(IReadOnlyCollection<Guid>? locationIds, CancellationToken ct = default);
    Task<RequestSource?> FindRequestAsync(Guid requestId, CancellationToken ct = default);
    Task<IReadOnlyList<RequestSource>> ListRequestsForOrderAsync(Guid orderId, CancellationToken ct = default);
    /// <summary>Saves the decision and moves the request to its new status in one unit. Creates no refund.</summary>
    Task SaveDecisionAsync(Guid requestId, string status, ChangeRequestDecision decision, CancellationToken ct = default);
}

public interface IStaffAccountService
{
    Task<StaffResult<StaffListView>> ListAsync(StaffPrincipal staff, Guid? locationId, CancellationToken ct = default);
    Task<StaffResult<CreatedStaffView>> CreateAsync(StaffPrincipal staff, CreateStaffInput? input, CancellationToken ct = default);
    Task<StaffResult<StaffAccountView>> DeactivateAsync(StaffPrincipal staff, Guid staffId, CancellationToken ct = default);
    Task<StaffResult<ChangeReviewList>> ListRequestsAsync(StaffPrincipal staff, string? status, Guid? locationId, CancellationToken ct = default);
    Task<StaffResult<DecisionView>> DecideAsync(StaffPrincipal staff, Guid requestId, DecideInput? input, CancellationToken ct = default);
    /// <summary>Whether an order carries the "refund pending admin review" flag; visible only to staff who may issue refunds.</summary>
    Task<StaffResult<RefundFlagView>> GetRefundFlagAsync(StaffPrincipal staff, Guid orderId, CancellationToken ct = default);
}

/// <summary>
/// Location staff management and change/cancellation review (UC-026, UC-027; AC-106..AC-108). A Location Admin manages crew managers of their
/// own location only (never a Central Admin, never another location, Q9). Requests are decided by the admin of the order's location or a Central
/// Admin; the decision is audited and emailed, and an approved cancellation never creates a refund (Q6, Q7).
/// </summary>
public sealed class StaffAccountService : IStaffAccountService, IApplicationService
{
    private readonly IStaffAccountRepository _repo;
    private readonly ILocationRepository _locations;
    private readonly IPasswordHasher _hasher;
    private readonly IAuditLog _audit;
    private readonly IChangeDecisionNotifier _notifier;
    private readonly TimeProvider _time;

    public StaffAccountService(
        IStaffAccountRepository repo, ILocationRepository locations, IPasswordHasher hasher, IAuditLog audit, IChangeDecisionNotifier notifier, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(repo);
        ArgumentNullException.ThrowIfNull(locations);
        ArgumentNullException.ThrowIfNull(hasher);
        ArgumentNullException.ThrowIfNull(audit);
        ArgumentNullException.ThrowIfNull(notifier);
        _repo = repo;
        _locations = locations;
        _hasher = hasher;
        _audit = audit;
        _notifier = notifier;
        _time = time ?? TimeProvider.System;
    }

    // ---- staff accounts (AC-106) ----

    public async Task<StaffResult<StaffListView>> ListAsync(StaffPrincipal staff, Guid? locationId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(staff);
        if (!StaffPolicy.Allows(staff.Role, StaffPermission.ManageCrewManagers) || (locationId is { } l && !InScope(staff, l)))
            return new StaffResult<StaffListView>(StaffOutcome.Forbidden);
        var scope = await ScopeAsync(staff, locationId, ct);
        var ids = scope.Select(s => s.Id).ToHashSet();
        var items = (await _repo.ListLocationStaffAsync(ct)).Where(u => u.LocationIds.Any(ids.Contains))
            .OrderBy(u => u.Name, StringComparer.OrdinalIgnoreCase).Select(u => ToView(staff, u, scope)).ToList();
        return new StaffResult<StaffListView>(StaffOutcome.Ok, new StaffListView(scope, items));
    }

    public async Task<StaffResult<CreatedStaffView>> CreateAsync(StaffPrincipal staff, CreateStaffInput? input, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(staff);
        if (!StaffPolicy.Allows(staff.Role, StaffPermission.ManageCrewManagers)) return new StaffResult<CreatedStaffView>(StaffOutcome.Forbidden);

        // Only crew managers can be created here: a Location Admin can never create a Central Admin (or another admin) (AC-106).
        var role = input?.Role is null ? StaffRole.LocationCrewManager : StaffAccountRules.ParseRole(input.Role);
        if (role is null)
            return new StaffResult<CreatedStaffView>(StaffOutcome.Invalid, Errors: new Dictionary<string, string> { ["role"] = "Choose a valid role." });
        if (!StaffAccountRules.IsManageableRole(role.Value)) return new StaffResult<CreatedStaffView>(StaffOutcome.Forbidden);

        var all = await ScopeAsync(staff, null, ct);
        var locationId = input?.LocationId ?? (all.Count == 1 ? all[0].Id : null);
        if (locationId is null)
            return new StaffResult<CreatedStaffView>(StaffOutcome.Invalid, Errors: new Dictionary<string, string> { ["locationId"] = "Choose a location." });
        if (!InScope(staff, locationId.Value)) return new StaffResult<CreatedStaffView>(StaffOutcome.Forbidden);

        var errors = new Dictionary<string, string>(StaffAccountRules.Validate(input?.Name, input?.Email));
        var location = await _locations.FindAsync(locationId.Value, ct);
        if (location is null) errors["locationId"] = "Choose a location.";
        if (errors.Count == 0 && await _repo.EmailExistsAsync(StaffUser.Normalize(input!.Email!), ct)) errors["email"] = "That email already has a staff account.";
        if (errors.Count > 0) return new StaffResult<CreatedStaffView>(StaffOutcome.Invalid, Errors: errors);

        var temporary = TemporaryPassword();
        var user = StaffUser.Create(input!.Email!, input.Name!, _hasher.Hash(temporary), role.Value, [locationId.Value]);
        var ev = StaffAccountEvent.Create(StaffAccountEvent.Created, staff.StaffId, user.Id, user.Role, locationId, _time.GetUtcNow());
        await _repo.AddStaffAsync(user, ev, ct);
        return new StaffResult<CreatedStaffView>(StaffOutcome.Ok, new CreatedStaffView(ToView(staff, user, [new LocationRef(location!.Id, location.Name)]), temporary));
    }

    public async Task<StaffResult<StaffAccountView>> DeactivateAsync(StaffPrincipal staff, Guid staffId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(staff);
        if (!StaffPolicy.Allows(staff.Role, StaffPermission.ManageCrewManagers)) return new StaffResult<StaffAccountView>(StaffOutcome.Forbidden);
        var user = await _repo.FindStaffAsync(staffId, ct);
        if (user is null) return new StaffResult<StaffAccountView>(StaffOutcome.NotFound, Message: "We could not find that staff member.");
        var locations = user.LocationIds;
        if (!StaffAccountRules.IsManageableRole(user.Role) || user.Id == staff.StaffId || locations.Count == 0 || !locations.All(l => InScope(staff, l)))
            return new StaffResult<StaffAccountView>(StaffOutcome.Forbidden);

        if (user.Active)
        {
            user.Deactivate();
            await _repo.SaveDeactivatedAsync(user, StaffAccountEvent.Create(StaffAccountEvent.Deactivated, staff.StaffId, user.Id, user.Role, locations[0], _time.GetUtcNow()), ct);
        }
        return new StaffResult<StaffAccountView>(StaffOutcome.Ok, ToView(staff, user, await ScopeAsync(staff, null, ct)));
    }

    // ---- change and cancellation review (AC-107, AC-108) ----

    public async Task<StaffResult<ChangeReviewList>> ListRequestsAsync(StaffPrincipal staff, string? status, Guid? locationId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(staff);
        if (!StaffPolicy.Allows(staff.Role, StaffPermission.ApproveChangeRequests) || (locationId is { } l && !InScope(staff, l)))
            return new StaffResult<ChangeReviewList>(StaffOutcome.Forbidden);
        var wanted = string.IsNullOrWhiteSpace(status) ? ChangeRequestStatus.Open : status.Trim().ToUpperInvariant();
        if (wanted is not (ChangeRequestStatus.Open or ChangeRequestStatus.Approved or ChangeRequestStatus.Denied or "ALL"))
            return new StaffResult<ChangeReviewList>(StaffOutcome.Invalid, Errors: new Dictionary<string, string> { ["status"] = "Choose OPEN, APPROVED, DENIED or ALL." });

        var scope = await ScopeAsync(staff, locationId, ct);
        var sources = await _repo.ListRequestsAsync(CanSeeAll(staff) && locationId is null ? null : scope.Select(s => s.Id).ToList(), ct);
        var items = sources.Where(s => wanted == "ALL" || StatusOf(s) == wanted)
            .OrderBy(s => s.Request.CreatedUtc).ThenBy(s => s.Request.Number, StringComparer.Ordinal)
            .Select(s => ToItem(staff, s, scope)).ToList();
        return new StaffResult<ChangeReviewList>(StaffOutcome.Ok, new ChangeReviewList(scope, items));
    }

    public async Task<StaffResult<DecisionView>> DecideAsync(StaffPrincipal staff, Guid requestId, DecideInput? input, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(staff);
        if (!StaffPolicy.Allows(staff.Role, StaffPermission.ApproveChangeRequests)) return new StaffResult<DecisionView>(StaffOutcome.Forbidden);
        var source = await _repo.FindRequestAsync(requestId, ct);
        if (source is null) return new StaffResult<DecisionView>(StaffOutcome.NotFound, Message: "We could not find that request.");
        // The order's location decides who may act: another location's admin gets 403 (AC-107).
        if (!InScope(staff, source.Request.LocationId)) return new StaffResult<DecisionView>(StaffOutcome.Forbidden);

        var errors = ChangeRequestDecision.Validate(input?.Decision, input?.Reason);
        if (errors.Count > 0) return new StaffResult<DecisionView>(StaffOutcome.Invalid, Errors: errors);
        if (StatusOf(source) != ChangeRequestStatus.Open)
            return new StaffResult<DecisionView>(StaffOutcome.Conflict, Message: "This request has already been decided.");

        var status = ChangeRequestDecision.StatusFor(input!.Decision)!;
        var reason = input.Reason!.Trim();
        var request = source.Request;
        var auditId = await _audit.RecordAsync(
            staff.StaffId, AuditEntry.AreaRefund, $"Change request {request.Number} {status.ToLowerInvariant()} ({request.Type.ToLowerInvariant()})",
            ChangeRequestStatus.Open, $"{status} on order {source.OrderNumber}: {reason}", ct);
        var decision = ChangeRequestDecision.Create(request.Id, status, reason, staff.StaffId, auditId, _time.GetUtcNow());
        // Only the request status and the decision are saved: no refund row is created here, even for an approved cancellation (AC-108).
        await _repo.SaveDecisionAsync(request.Id, status, decision, ct);

        var emailed = !string.IsNullOrWhiteSpace(source.CustomerEmail)
            && await _notifier.SendAsync(new ChangeDecisionMessage(source.CustomerEmail, source.CustomerName, request.Number, source.OrderNumber, request.Type, status == ChangeRequestStatus.Approved, reason), ct);

        var decided = source with { Decision = decision };
        var scope = await ScopeAsync(staff, null, ct);
        return new StaffResult<DecisionView>(StaffOutcome.Ok, new DecisionView(ToItem(staff, decided, scope), auditId, emailed, false));
    }

    public async Task<StaffResult<RefundFlagView>> GetRefundFlagAsync(StaffPrincipal staff, Guid orderId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(staff);
        if (!StaffPolicy.Allows(staff.Role, StaffPermission.IssueRefunds)) return new StaffResult<RefundFlagView>(StaffOutcome.Forbidden);
        var requests = await _repo.ListRequestsForOrderAsync(orderId, ct);
        if (requests.Count == 0) return new StaffResult<RefundFlagView>(StaffOutcome.Ok, new RefundFlagView(false, null));
        var visible = requests.Where(r => InScope(staff, r.Request.LocationId)).ToList();
        if (visible.Count == 0) return new StaffResult<RefundFlagView>(StaffOutcome.Forbidden);
        var pending = visible.FirstOrDefault(IsRefundPending);
        return new StaffResult<RefundFlagView>(StaffOutcome.Ok, new RefundFlagView(pending is not null, pending?.Request.Number));
    }

    // ---- helpers ----

    private static bool CanSeeAll(StaffPrincipal p) => StaffPolicy.Allows(p.Role, StaffPermission.ViewAllLocations);

    /// <summary>Central Admin reaches every location; others only their own. A request without a known location is Central Admin only.</summary>
    private static bool InScope(StaffPrincipal p, Guid? locationId) => CanSeeAll(p) || (locationId is { } l && p.LocationIds.Contains(l));

    private async Task<IReadOnlyList<LocationRef>> ScopeAsync(StaffPrincipal staff, Guid? locationId, CancellationToken ct)
    {
        var all = await _locations.ListAsync(ct);
        return all.Where(l => locationId is { } want ? l.Id == want : InScope(staff, l.Id)).OrderBy(l => l.Name, StringComparer.OrdinalIgnoreCase)
            .Select(l => new LocationRef(l.Id, l.Name)).ToList();
    }

    /// <summary>The decision, once saved, is the truth; until then the request's own status.</summary>
    private static string StatusOf(RequestSource s) => s.Decision?.Outcome ?? s.Request.Status;

    private static bool IsRefundPending(RequestSource s) =>
        StatusOf(s) == ChangeRequestStatus.Approved && s.Request.Type == ChangeRequestTypes.Cancel && !s.HasRefund;

    private static ChangeReviewItem ToItem(StaffPrincipal staff, RequestSource s, IReadOnlyList<LocationRef> scope)
    {
        var r = s.Request;
        return new ChangeReviewItem(
            r.Id, r.Number, r.OrderId, s.OrderNumber, s.CustomerName, r.Type, StatusOf(s), r.Reason, r.RequestedDate, r.CreatedUtc, r.LocationId,
            scope.FirstOrDefault(l => l.Id == r.LocationId)?.Name, s.Decision?.Reason, s.Decision?.DecidedUtc,
            StaffPolicy.Allows(staff.Role, StaffPermission.IssueRefunds) && IsRefundPending(s));
    }

    private static StaffAccountView ToView(StaffPrincipal viewer, StaffUser u, IReadOnlyList<LocationRef> scope) => new(
        u.Id, u.Name, u.Email, StaffPolicy.ToCode(u.Role), RoleLabel(u.Role), u.Active,
        u.LocationIds.Select(id => scope.FirstOrDefault(l => l.Id == id) ?? new LocationRef(id, "")).ToList(),
        u.Active && StaffAccountRules.IsManageableRole(u.Role) && u.Id != viewer.StaffId && u.LocationIds.Count > 0 && u.LocationIds.All(l => InScope(viewer, l)));

    private static string RoleLabel(StaffRole role) => role switch
    {
        StaffRole.LocationCrewManager => "Location Crew Manager",
        StaffRole.LocationAdmin => "Location Admin",
        _ => "Central Admin",
    };

    private static string TemporaryPassword() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(15)).Replace('+', '-').Replace('/', '_').TrimEnd('=') + "-9aZ";
}
