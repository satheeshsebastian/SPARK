using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Spark.Domain.Identity;

namespace Spark.Application.Identity;

public sealed record RegisterRequest(string? Email, string? Password, string? Name);
public sealed record SignInRequest(string? Email, string? Password);
public sealed record SignInTokens(string AccessToken, string RefreshToken, DateTimeOffset ExpiresAt);

public enum RegisterOutcome { Accepted, Invalid, PasswordPolicy }
public enum SignInOutcome { Success, InvalidCredentials, Throttled }

public sealed record RegisterResult(RegisterOutcome Outcome, IReadOnlyDictionary<string, string> Errors)
{
    public static RegisterResult Accepted() => new(RegisterOutcome.Accepted, new Dictionary<string, string>());
}

public sealed record SignInResult(SignInOutcome Outcome, SignInTokens? Tokens = null, int? RetryAfterSeconds = null);

public interface IAccountService
{
    Task<RegisterResult> RegisterAsync(RegisterRequest request, CancellationToken ct = default);
    Task<SignInResult> SignInAsync(SignInRequest request, CancellationToken ct = default);
}

public interface IAccountRepository
{
    Task<Account?> FindByEmailAsync(string normalizedEmail, CancellationToken ct = default);
    /// <summary>Persists the account and its queued verification email atomically (outbox).</summary>
    Task AddRegistrationAsync(Account account, QueuedEmail verificationEmail, CancellationToken ct = default);
    Task SaveAsync(Account account, CancellationToken ct = default);
}

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string hash);
}

/// <summary>PBKDF2-HMAC-SHA256 with a per-password random salt; stored as <c>v1.iterations.salt.hash</c>.</summary>
public sealed class Pbkdf2PasswordHasher : IPasswordHasher, IApplicationService
{
    private const int Iterations = 210_000;
    private const int SaltSize = 16;
    private const int KeySize = 32;

    public string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var key = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, KeySize);
        return $"v1.{Iterations}.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(key)}";
    }

    public bool Verify(string password, string hash)
    {
        var parts = hash.Split('.');
        if (parts.Length != 4 || parts[0] != "v1" || !int.TryParse(parts[1], out var iterations) || iterations < 1) return false;
        try
        {
            var salt = Convert.FromBase64String(parts[2]);
            var expected = Convert.FromBase64String(parts[3]);
            var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (FormatException)
        {
            return false;
        }
    }
}

/// <summary>Customer registration and sign-in (UC-001; AC-002, AC-003, AC-004).</summary>
public sealed partial class AccountService : IAccountService, IApplicationService
{
    public const int MinPasswordLength = 12;
    private static readonly TimeSpan AccessTokenLifetime = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(30);

    // Attempts against emails that have no account are throttled identically so the 429 never reveals existence.
    private static readonly ConcurrentDictionary<string, (int Count, DateTimeOffset? LockedUntil)> UnknownAttempts = new();
    private static readonly Lazy<string> DummyHash = new(() => new Pbkdf2PasswordHasher().Hash("not-a-real-password!1"));

    private readonly IAccountRepository _accounts;
    private readonly IPasswordHasher _hasher;
    private readonly TimeProvider _time;

    public AccountService(IAccountRepository accounts, IPasswordHasher hasher, TimeProvider? time = null)
    {
        _accounts = accounts;
        _hasher = hasher;
        _time = time ?? TimeProvider.System;
    }

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EmailPattern();

    public static bool IsPasswordCompliant(string? password) =>
        password is { Length: >= MinPasswordLength }
        && password.Any(char.IsDigit)
        && password.Any(c => !char.IsLetterOrDigit(c) && !char.IsWhiteSpace(c));

    public async Task<RegisterResult> RegisterAsync(RegisterRequest request, CancellationToken ct = default)
    {
        var errors = new Dictionary<string, string>();
        var email = request.Email?.Trim();
        var name = request.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 100) errors["name"] = "Enter your full name (up to 100 characters).";
        if (string.IsNullOrEmpty(email) || email.Length > 254 || !EmailPattern().IsMatch(email))
            errors["email"] = "Enter a valid email address, like name@example.com.";
        if (errors.Count > 0) return new RegisterResult(RegisterOutcome.Invalid, errors);
        if (!IsPasswordCompliant(request.Password) || request.Password!.Length > 128)
            return new RegisterResult(RegisterOutcome.PasswordPolicy, new Dictionary<string, string>
            {
                ["password"] = "Password must be at least 12 characters and include a number and a symbol.",
            });

        var now = _time.GetUtcNow();
        var normalized = Account.Normalize(email!);
        // An existing email is answered exactly like a new one (no enumeration): nothing is created or sent.
        if (await _accounts.FindByEmailAsync(normalized, ct) is not null) return RegisterResult.Accepted();

        var token = NewToken();
        var account = Account.Create(email!, name!, _hasher.Hash(request.Password!), HashToken(token), now);
        await _accounts.AddRegistrationAsync(account, QueuedEmail.Verification(account.Id, account.Email, token, now), ct);
        return RegisterResult.Accepted();
    }

    public async Task<SignInResult> SignInAsync(SignInRequest request, CancellationToken ct = default)
    {
        var now = _time.GetUtcNow();
        var email = request.Email?.Trim();
        var password = request.Password ?? "";
        if (string.IsNullOrEmpty(email) || password.Length == 0) return new SignInResult(SignInOutcome.InvalidCredentials);

        var normalized = Account.Normalize(email);
        var account = await _accounts.FindByEmailAsync(normalized, ct);

        if (account is null)
        {
            _hasher.Verify(password, DummyHash.Value); // equalise timing
            return RecordUnknownFailure(normalized, now);
        }

        if (account.IsLocked(now)) return Throttled(account.LockedUntil!.Value, now);

        if (!_hasher.Verify(password, account.PasswordHash))
        {
            account.RecordFailedSignIn(now);
            await _accounts.SaveAsync(account, ct);
            return account.IsLocked(now) ? Throttled(account.LockedUntil!.Value, now) : new SignInResult(SignInOutcome.InvalidCredentials);
        }

        var access = NewToken();
        var refresh = NewToken();
        account.RecordSuccessfulSignIn(HashToken(refresh), now.Add(RefreshTokenLifetime));
        await _accounts.SaveAsync(account, ct);
        return new SignInResult(SignInOutcome.Success, new SignInTokens(access, refresh, now.Add(AccessTokenLifetime)));
    }

    private static SignInResult Throttled(DateTimeOffset until, DateTimeOffset now) =>
        new(SignInOutcome.Throttled, RetryAfterSeconds: Math.Max(1, (int)Math.Ceiling((until - now).TotalSeconds)));

    private static SignInResult RecordUnknownFailure(string normalized, DateTimeOffset now)
    {
        if (UnknownAttempts.Count > 10_000)
            foreach (var kv in UnknownAttempts.Where(k => k.Value.LockedUntil is { } u && u <= now).ToList()) UnknownAttempts.TryRemove(kv.Key, out _);

        var state = UnknownAttempts.AddOrUpdate(
            normalized,
            _ => (1, null),
            (_, s) =>
            {
                if (s.LockedUntil is { } u)
                    return u > now ? s : (1, null);
                var c = s.Count + 1;
                return (c, c >= Account.MaxFailedAttempts ? now.Add(Account.LockDuration) : null);
            });
        return state.LockedUntil is { } until && until > now
            ? Throttled(until, now)
            : new SignInResult(SignInOutcome.InvalidCredentials);
    }

    private static string NewToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).Replace('+', '-').Replace('/', '_').TrimEnd('=');

    private static string HashToken(string token) => Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token)));
}
