using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Spark.Domain.Authorization;

namespace Spark.Infrastructure.Authorization;

/// <summary>Schema: StaffUsers (unique NormalizedEmail, Role, LocationIdsCsv, lockout) and StaffSessions (unique TokenHash).</summary>
public sealed class StaffRoleConfiguration : IEntityTypeConfiguration<StaffUser>, IEntityTypeConfiguration<StaffSession>
{
    public void Configure(EntityTypeBuilder<StaffUser> b)
    {
        b.ToTable("StaffUsers");
        b.HasKey(u => u.Id);
        b.Property(u => u.Email).HasMaxLength(254).IsRequired();
        b.Property(u => u.NormalizedEmail).HasMaxLength(254).IsRequired();
        b.HasIndex(u => u.NormalizedEmail).IsUnique();
        b.Property(u => u.Name).HasMaxLength(100).IsRequired();
        b.Property(u => u.PasswordHash).HasMaxLength(256).IsRequired();
        b.Property(u => u.Role).HasConversion<string>().HasMaxLength(30);
        b.Property(u => u.LocationIdsCsv).HasMaxLength(2000);
        b.Ignore(u => u.LocationIds);
    }

    public void Configure(EntityTypeBuilder<StaffSession> b)
    {
        b.ToTable("StaffSessions");
        b.HasKey(s => s.Id);
        b.Property(s => s.TokenHash).HasMaxLength(64).IsRequired();
        b.HasIndex(s => s.TokenHash).IsUnique();
        b.HasIndex(s => s.StaffUserId);
    }
}
