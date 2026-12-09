using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Spark.Domain.Identity;

namespace Spark.Infrastructure.Identity;

/// <summary>
/// Schema (applied by assembly scan; tables are created by the persistence strategy chosen in US-001):
/// Accounts(Id pk, NormalizedEmail unique, Email, Name, PasswordHash, EmailVerified, verification/refresh token hashes, lockout fields)
/// and QueuedEmails (outbox for verification emails).
/// </summary>
public sealed class AccountConfiguration : IEntityTypeConfiguration<Account>, IEntityTypeConfiguration<QueuedEmail>
{
    public void Configure(EntityTypeBuilder<Account> b)
    {
        b.ToTable("Accounts");
        b.HasKey(a => a.Id);
        b.Property(a => a.Email).HasMaxLength(254).IsRequired();
        b.Property(a => a.NormalizedEmail).HasMaxLength(254).IsRequired();
        b.HasIndex(a => a.NormalizedEmail).IsUnique();
        b.Property(a => a.Name).HasMaxLength(100).IsRequired();
        b.Property(a => a.PasswordHash).HasMaxLength(256).IsRequired();
        b.Property(a => a.VerificationTokenHash).HasMaxLength(64);
        b.Property(a => a.RefreshTokenHash).HasMaxLength(64);
    }

    public void Configure(EntityTypeBuilder<QueuedEmail> b)
    {
        b.ToTable("QueuedEmails");
        b.HasKey(e => e.Id);
        b.Property(e => e.To).HasMaxLength(254).IsRequired();
        b.Property(e => e.Template).HasMaxLength(50).IsRequired();
        b.Property(e => e.Token).HasMaxLength(64).IsRequired();
        b.HasIndex(e => e.AccountId);
    }
}
