namespace Spark.Domain.Identity;

/// <summary>Customer account (customer realm, ADR-005). Holds only a password hash, never the password.</summary>
public sealed class Account
{
    public const int MaxFailedAttempts = 5;
    public static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(15);

    private Account() { }

    public Guid Id { get; private set; }
    public string Email { get; private set; } = "";
    public string NormalizedEmail { get; private set; } = "";
    public string Name { get; private set; } = "";
    public string PasswordHash { get; private set; } = "";
    public bool EmailVerified { get; private set; }
    public string? VerificationTokenHash { get; private set; }
    public DateTimeOffset? VerificationExpiresAt { get; private set; }
    public int FailedSignInCount { get; private set; }
    public DateTimeOffset? LockedUntil { get; private set; }
    public string? RefreshTokenHash { get; private set; }
    public DateTimeOffset? RefreshExpiresAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static string Normalize(string email) => email.Trim().ToLowerInvariant();

    public static Account Create(string email, string name, string passwordHash, string verificationTokenHash, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(email)) throw new ArgumentException("Email is required.", nameof(email));
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Name is required.", nameof(name));
        if (string.IsNullOrEmpty(passwordHash)) throw new ArgumentException("Password hash is required.", nameof(passwordHash));
        return new Account
        {
            Id = Guid.NewGuid(),
            Email = email.Trim(),
            NormalizedEmail = Normalize(email),
            Name = name.Trim(),
            PasswordHash = passwordHash,
            VerificationTokenHash = verificationTokenHash,
            VerificationExpiresAt = now.AddHours(24),
            CreatedAt = now,
        };
    }

    public bool IsLocked(DateTimeOffset now) => LockedUntil is { } until && until > now;

    /// <summary>Counts a failed sign-in; the fifth consecutive failure locks the account for 15 minutes.</summary>
    public void RecordFailedSignIn(DateTimeOffset now)
    {
        if (LockedUntil is { } until && until <= now) { FailedSignInCount = 0; LockedUntil = null; }
        FailedSignInCount++;
        if (FailedSignInCount >= MaxFailedAttempts) LockedUntil = now.Add(LockDuration);
    }

    public void RecordSuccessfulSignIn(string refreshTokenHash, DateTimeOffset refreshExpiresAt)
    {
        FailedSignInCount = 0;
        LockedUntil = null;
        RefreshTokenHash = refreshTokenHash;
        RefreshExpiresAt = refreshExpiresAt;
    }
}

/// <summary>Outbox row: a verification email waiting for the mail sender. Never logged.</summary>
public sealed class QueuedEmail
{
    private QueuedEmail() { }

    public Guid Id { get; private set; }
    public Guid AccountId { get; private set; }
    public string To { get; private set; } = "";
    public string Template { get; private set; } = "";
    public string Token { get; private set; } = "";
    public DateTimeOffset QueuedAt { get; private set; }
    public DateTimeOffset? SentAt { get; private set; }

    public static QueuedEmail Verification(Guid accountId, string to, string token, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(), AccountId = accountId, To = to, Template = "verify-email", Token = token, QueuedAt = now,
    };
}
