namespace Spark.Domain.Authorization;

/// <summary>Staff roles (contract identity v1). Deny by default: a role only has what <see cref="StaffPolicy"/> grants.</summary>
public enum StaffRole { LocationCrewManager, LocationAdmin, CentralAdmin }

public enum StaffPermission
{
    /// <summary>Baseline: any signed-in staff member (customers never hold it).</summary>
    StaffAccess,
    ViewBookings,
    UpdateOrderStatus,
    SetCapacity,
    ApproveChangeRequests,
    IssueRefunds,
    ChangePrices,
    ChangePackages,
    ChangeDiscountLoyaltyRules,
    ManageLocations,
    ManageCrewManagers,
    ViewAllLocations,
    ManageRoles,
}

public sealed record PermissionRow(string Label, StaffPermission[] Permissions);

/// <summary>Role x permission matrix (prototype SCR-061; Q7, Q9). The refund role set is configurable later (O-17).</summary>
public static class StaffPolicy
{
    private static readonly StaffPermission[] Crew =
        [StaffPermission.StaffAccess, StaffPermission.ViewBookings, StaffPermission.UpdateOrderStatus, StaffPermission.SetCapacity];

    private static readonly StaffPermission[] Admin =
        [.. Crew, StaffPermission.ApproveChangeRequests, StaffPermission.IssueRefunds, StaffPermission.ManageCrewManagers];

    private static readonly StaffPermission[] Central =
        [.. Admin, StaffPermission.ChangePrices, StaffPermission.ChangePackages, StaffPermission.ChangeDiscountLoyaltyRules,
         StaffPermission.ManageLocations, StaffPermission.ViewAllLocations, StaffPermission.ManageRoles];

    /// <summary>Rows shown on the Roles and permissions screen, in prototype order.</summary>
    public static IReadOnlyList<PermissionRow> Rows { get; } =
    [
        new("View bookings (own location)", [StaffPermission.ViewBookings]),
        new("Update order status", [StaffPermission.UpdateOrderStatus]),
        new("Set capacity", [StaffPermission.SetCapacity]),
        new("Approve or deny change requests", [StaffPermission.ApproveChangeRequests]),
        new("Issue refunds", [StaffPermission.IssueRefunds]),
        new("Change prices, discounts, loyalty rules",
            [StaffPermission.ChangePrices, StaffPermission.ChangePackages, StaffPermission.ChangeDiscountLoyaltyRules]),
        new("Manage locations", [StaffPermission.ManageLocations]),
        new("Manage crew managers", [StaffPermission.ManageCrewManagers]),
        new("View all locations", [StaffPermission.ViewAllLocations]),
    ];

    public static bool Allows(StaffRole role, StaffPermission permission) => role switch
    {
        StaffRole.LocationCrewManager => Crew.Contains(permission),
        StaffRole.LocationAdmin => Admin.Contains(permission),
        StaffRole.CentralAdmin => Central.Contains(permission),
        _ => false,
    };

    public static string ToCode(StaffRole role) => role switch
    {
        StaffRole.LocationCrewManager => "LOCATION_CREW_MANAGER",
        StaffRole.LocationAdmin => "LOCATION_ADMIN",
        StaffRole.CentralAdmin => "CENTRAL_ADMIN",
        _ => throw new ArgumentOutOfRangeException(nameof(role)),
    };
}

/// <summary>Staff-realm user (ADR-005, separate from customer <c>Account</c>). Holds a password hash, never the password.</summary>
public sealed class StaffUser
{
    public const int MaxFailedAttempts = 5;
    public static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(15);

    private StaffUser() { }

    public Guid Id { get; private set; }
    public string Email { get; private set; } = "";
    public string NormalizedEmail { get; private set; } = "";
    public string Name { get; private set; } = "";
    public string PasswordHash { get; private set; } = "";
    public StaffRole Role { get; private set; }
    public string LocationIdsCsv { get; private set; } = "";
    public bool Active { get; private set; } = true;
    public int FailedSignInCount { get; private set; }
    public DateTimeOffset? LockedUntil { get; private set; }

    public IReadOnlyList<Guid> LocationIds =>
        LocationIdsCsv.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Guid.Parse).ToList();

    public static string Normalize(string email) => email.Trim().ToLowerInvariant();

    public static StaffUser Create(string email, string name, string passwordHash, StaffRole role, IEnumerable<Guid> locationIds)
    {
        if (string.IsNullOrWhiteSpace(email)) throw new ArgumentException("Email is required.", nameof(email));
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Name is required.", nameof(name));
        if (string.IsNullOrEmpty(passwordHash)) throw new ArgumentException("Password hash is required.", nameof(passwordHash));
        if (!Enum.IsDefined(role)) throw new ArgumentOutOfRangeException(nameof(role));
        var locations = locationIds.Distinct().ToList();
        if (role != StaffRole.CentralAdmin && locations.Count == 0)
            throw new ArgumentException("Location staff need at least one location.", nameof(locationIds));
        return new StaffUser
        {
            Id = Guid.NewGuid(),
            Email = email.Trim(),
            NormalizedEmail = Normalize(email),
            Name = name.Trim(),
            PasswordHash = passwordHash,
            Role = role,
            LocationIdsCsv = string.Join(',', locations),
        };
    }

    public bool IsLocked(DateTimeOffset now) => LockedUntil is { } u && u > now;

    public void RecordFailedSignIn(DateTimeOffset now)
    {
        if (LockedUntil is { } u && u <= now) { FailedSignInCount = 0; LockedUntil = null; }
        FailedSignInCount++;
        if (FailedSignInCount >= MaxFailedAttempts) LockedUntil = now.Add(LockDuration);
    }

    public void RecordSuccessfulSignIn() { FailedSignInCount = 0; LockedUntil = null; }

    public void Deactivate() => Active = false;
}

/// <summary>Staff access-token session; only the SHA-256 of the token is stored.</summary>
public sealed class StaffSession
{
    private StaffSession() { }

    public Guid Id { get; private set; }
    public Guid StaffUserId { get; private set; }
    public string TokenHash { get; private set; } = "";
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static StaffSession Create(Guid staffUserId, string tokenHash, DateTimeOffset now, TimeSpan lifetime) => new()
    {
        Id = Guid.NewGuid(), StaffUserId = staffUserId, TokenHash = tokenHash, CreatedAt = now, ExpiresAt = now.Add(lifetime),
    };

    public bool IsExpired(DateTimeOffset now) => ExpiresAt <= now;
}
