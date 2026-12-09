using System.Security.Cryptography;
using Spark.Application.Identity;
using Spark.Domain.Authorization;

namespace Spark.Application.Authorization;

public sealed record StaffPrincipal(Guid StaffId, StaffRole Role, IReadOnlyList<Guid> LocationIds);

public enum StaffSignInOutcome { Success, InvalidCredentials }
public sealed record StaffSignInResult(StaffSignInOutcome Outcome, string? AccessToken = null, DateTimeOffset? ExpiresAt = null, StaffPrincipal? Principal = null);

/// <summary>Authenticated = valid staff session; Expired = a staff session that has lapsed; NotStaff = any other credential (customer, unknown, malformed).</summary>
public enum StaffAuthOutcome { Authenticated, Expired, NotStaff }
public sealed record StaffAuthResult(StaffAuthOutcome Outcome, StaffPrincipal? Principal = null);

public enum AccessDecision { Allowed, DeniedRole, DeniedLocation }

public interface IStaffRoleService
{
    Task<StaffSignInResult> SignInAsync(string? email, string? password, CancellationToken ct = default);
    Task<StaffAuthResult> AuthenticateAsync(string? accessToken, CancellationToken ct = default);
    AccessDecision Authorize(StaffPrincipal principal, IReadOnlyCollection<StaffPermission> required, string? locationId);
    IReadOnlyList<PermissionRow> PermissionMatrix();
}

public interface IStaffRepository
{
    Task<StaffUser?> FindByEmailAsync(string normalizedEmail, CancellationToken ct = default);
    Task<StaffUser?> FindByIdAsync(Guid id, CancellationToken ct = default);
    Task<StaffSession?> FindSessionAsync(string tokenHash, CancellationToken ct = default);
    Task AddSessionAsync(StaffSession session, CancellationToken ct = default);
    Task SaveAsync(StaffUser user, CancellationToken ct = default);
}

/// <summary>Maps a staff route to the permissions it needs. Endpoint metadata can add more; this is the deny-by-default floor.</summary>
public static class StaffRouteRules
{
    public const string Prefix = "/api/v1/staff";
    public const string AuthPrefix = "/api/v1/staff/auth";

    public static bool IsStaffPath(string path) => IsUnder(path, Prefix);

    /// <summary>The staff sign-in endpoints are the only anonymous staff routes.</summary>
    public static bool IsStaffAuthPath(string path) => IsUnder(path, AuthPrefix);

    private static bool IsUnder(string path, string prefix) =>
        path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
        && (path.Length == prefix.Length || path[prefix.Length] == '/');

    public static IReadOnlyList<StaffPermission> Resolve(string method, string path)
    {
        var perms = new HashSet<StaffPermission> { StaffPermission.StaffAccess };
        var write = !(HttpMethods.Contains(method));
        var segments = path.ToLowerInvariant().Split('/', StringSplitOptions.RemoveEmptyEntries);
        foreach (var s in segments)
        {
            if (s == "roles") perms.Add(StaffPermission.ManageRoles);
            if (!write) continue;
            switch (s)
            {
                case "refund" or "refunds": perms.Add(StaffPermission.IssueRefunds); break;
                case "price" or "prices" or "pricing": perms.Add(StaffPermission.ChangePrices); break;
                case "package" or "packages": perms.Add(StaffPermission.ChangePackages); break;
                case "discount" or "discounts" or "loyalty": perms.Add(StaffPermission.ChangeDiscountLoyaltyRules); break;
                case "location" or "locations": perms.Add(StaffPermission.ManageLocations); break;
                case "crew-managers" or "crew": perms.Add(StaffPermission.ManageCrewManagers); break;
            }
        }
        return perms.ToList();
    }

    private static readonly HashSet<string> HttpMethods = new(StringComparer.OrdinalIgnoreCase) { "GET", "HEAD", "OPTIONS" };
}

/// <summary>Staff sign-in, token validation and role + location authorization (UC-021; AC-005, AC-006).</summary>
public sealed class StaffRoleService : IStaffRoleService, IApplicationService
{
    private static readonly TimeSpan AccessTokenLifetime = TimeSpan.FromMinutes(30);
    private static readonly Lazy<string> DummyHash = new(() => new Pbkdf2PasswordHasher().Hash("not-a-real-password!1"));

    private readonly IStaffRepository _staff;
    private readonly IPasswordHasher _hasher;
    private readonly TimeProvider _time;

    public StaffRoleService(IStaffRepository staff, IPasswordHasher hasher, TimeProvider? time = null)
    {
        _staff = staff;
        _hasher = hasher;
        _time = time ?? TimeProvider.System;
    }

    public async Task<StaffSignInResult> SignInAsync(string? email, string? password, CancellationToken ct = default)
    {
        var invalid = new StaffSignInResult(StaffSignInOutcome.InvalidCredentials);
        var now = _time.GetUtcNow();
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(password) || email.Length > 254 || password.Length > 128) return invalid;

        var user = await _staff.FindByEmailAsync(StaffUser.Normalize(email), ct);
        if (user is null || !user.Active)
        {
            _hasher.Verify(password, DummyHash.Value); // equalise timing; customer emails land here too
            return invalid;
        }
        // Locked accounts answer exactly like a wrong password (no account-existence signal).
        if (user.IsLocked(now)) return invalid;
        if (!_hasher.Verify(password, user.PasswordHash))
        {
            user.RecordFailedSignIn(now);
            await _staff.SaveAsync(user, ct);
            return invalid;
        }

        user.RecordSuccessfulSignIn();
        await _staff.SaveAsync(user, ct);
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).Replace('+', '-').Replace('/', '_').TrimEnd('=');
        var session = StaffSession.Create(user.Id, HashToken(token), now, AccessTokenLifetime);
        await _staff.AddSessionAsync(session, ct);
        return new StaffSignInResult(StaffSignInOutcome.Success, token, session.ExpiresAt, ToPrincipal(user));
    }

    public async Task<StaffAuthResult> AuthenticateAsync(string? accessToken, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(accessToken) || accessToken.Length > 256) return new StaffAuthResult(StaffAuthOutcome.NotStaff);
        var session = await _staff.FindSessionAsync(HashToken(accessToken), ct);
        if (session is null) return new StaffAuthResult(StaffAuthOutcome.NotStaff);
        if (session.IsExpired(_time.GetUtcNow())) return new StaffAuthResult(StaffAuthOutcome.Expired);
        var user = await _staff.FindByIdAsync(session.StaffUserId, ct);
        if (user is null || !user.Active) return new StaffAuthResult(StaffAuthOutcome.NotStaff);
        return new StaffAuthResult(StaffAuthOutcome.Authenticated, ToPrincipal(user));
    }

    public AccessDecision Authorize(StaffPrincipal principal, IReadOnlyCollection<StaffPermission> required, string? locationId)
    {
        if (required.Any(p => !StaffPolicy.Allows(principal.Role, p))) return AccessDecision.DeniedRole;
        if (locationId is not null && !StaffPolicy.Allows(principal.Role, StaffPermission.ViewAllLocations))
        {
            if (!Guid.TryParse(locationId, out var id) || !principal.LocationIds.Contains(id)) return AccessDecision.DeniedLocation;
        }
        return AccessDecision.Allowed;
    }

    public IReadOnlyList<PermissionRow> PermissionMatrix() => StaffPolicy.Rows;

    private static StaffPrincipal ToPrincipal(StaffUser u) => new(u.Id, u.Role, u.LocationIds);

    private static string HashToken(string token) => Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token)));
}
