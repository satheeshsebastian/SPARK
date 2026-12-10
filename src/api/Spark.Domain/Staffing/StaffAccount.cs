using System.Net.Mail;
using Spark.Domain.Authorization;
using Spark.Domain.Orders;

namespace Spark.Domain.Staffing;

/// <summary>What a Location Admin may do with staff accounts (Q9) and the validation of a new crew manager.</summary>
public static class StaffAccountRules
{
    public const int MaxNameLength = 100;
    public const int MaxEmailLength = 254;

    /// <summary>The only role a Location Admin may create; Central Admin and Location Admin accounts are never created here.</summary>
    public static bool IsManageableRole(StaffRole role) => role == StaffRole.LocationCrewManager;

    /// <summary>Parses a role code such as <c>LOCATION_CREW_MANAGER</c>; null when it is not a known staff role.</summary>
    public static StaffRole? ParseRole(string? code)
    {
        foreach (var role in Enum.GetValues<StaffRole>())
            if (string.Equals(StaffPolicy.ToCode(role), code?.Trim(), StringComparison.OrdinalIgnoreCase)) return role;
        return null;
    }

    public static IReadOnlyDictionary<string, string> Validate(string? name, string? email)
    {
        var errors = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(name)) errors["name"] = "Enter a name.";
        else if (name.Trim().Length > MaxNameLength) errors["name"] = $"Keep the name under {MaxNameLength} characters.";
        if (string.IsNullOrWhiteSpace(email)) errors["email"] = "Enter a work email.";
        else if (email.Trim().Length > MaxEmailLength || !IsEmail(email.Trim())) errors["email"] = "Enter a valid email address.";
        return errors;
    }

    private static bool IsEmail(string value)
    {
        if (!MailAddress.TryCreate(value, out var m) || m.Address != value) return false;
        return value[(value.IndexOf('@') + 1)..].Contains('.');
    }
}

/// <summary>Append-only record of a staff account change (created, deactivated), written with the change itself (AC-106).</summary>
public sealed class StaffAccountEvent
{
    public const string Created = "CREATED";
    public const string Deactivated = "DEACTIVATED";

    private StaffAccountEvent() { }

    public Guid Id { get; private set; }
    public DateTimeOffset AtUtc { get; private set; }
    public Guid ActorId { get; private set; }
    public Guid TargetStaffId { get; private set; }
    public string Action { get; private set; } = "";
    public StaffRole TargetRole { get; private set; }
    /// <summary>The location the account belongs to; null only for accounts without one.</summary>
    public Guid? LocationId { get; private set; }

    public static StaffAccountEvent Create(string action, Guid actorId, Guid targetStaffId, StaffRole targetRole, Guid? locationId, DateTimeOffset at)
    {
        if (action is not (Created or Deactivated)) throw new ArgumentOutOfRangeException(nameof(action));
        if (actorId == Guid.Empty || targetStaffId == Guid.Empty) throw new ArgumentException("Actor and target are required.");
        return new StaffAccountEvent { Id = Guid.NewGuid(), AtUtc = at, ActorId = actorId, TargetStaffId = targetStaffId, Action = action, TargetRole = targetRole, LocationId = locationId };
    }
}

/// <summary>
/// A staff decision on a change or cancellation request (AC-107). One per request; it records who decided, why and the audit entry.
/// An approved cancellation never creates a refund (AC-108): the order only carries a "refund pending admin review" flag.
/// </summary>
public sealed class ChangeRequestDecision
{
    public const string Approve = "APPROVE";
    public const string Deny = "DENY";

    private ChangeRequestDecision() { }

    public Guid Id { get; private set; }
    public Guid ChangeRequestId { get; private set; }
    /// <summary><see cref="ChangeRequestStatus.Approved"/> or <see cref="ChangeRequestStatus.Denied"/>.</summary>
    public string Outcome { get; private set; } = "";
    public string Reason { get; private set; } = "";
    public Guid DecidedBy { get; private set; }
    public Guid AuditEntryId { get; private set; }
    public DateTimeOffset DecidedUtc { get; private set; }

    /// <summary>The status the request takes for a decision word (APPROVE or DENY); null for anything else.</summary>
    public static string? StatusFor(string? decision) => decision?.Trim().ToUpperInvariant() switch
    {
        Approve => ChangeRequestStatus.Approved,
        Deny => ChangeRequestStatus.Denied,
        _ => null,
    };

    public static IReadOnlyDictionary<string, string> Validate(string? decision, string? reason)
    {
        var errors = new Dictionary<string, string>();
        if (StatusFor(decision) is null) errors["decision"] = "Choose approve or deny.";
        if (string.IsNullOrWhiteSpace(reason)) errors["reason"] = "Enter a decision reason.";
        else if (reason.Trim().Length > ChangeRequest.MaxReasonLength) errors["reason"] = $"Keep the reason under {ChangeRequest.MaxReasonLength} characters.";
        return errors;
    }

    public static ChangeRequestDecision Create(Guid changeRequestId, string status, string reason, Guid decidedBy, Guid auditEntryId, DateTimeOffset now)
    {
        if (changeRequestId == Guid.Empty || decidedBy == Guid.Empty) throw new ArgumentException("Request and decider are required.");
        if (status is not (ChangeRequestStatus.Approved or ChangeRequestStatus.Denied)) throw new ArgumentOutOfRangeException(nameof(status));
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return new ChangeRequestDecision
        {
            Id = Guid.NewGuid(), ChangeRequestId = changeRequestId, Outcome = status, Reason = reason.Trim(), DecidedBy = decidedBy, AuditEntryId = auditEntryId, DecidedUtc = now,
        };
    }
}
