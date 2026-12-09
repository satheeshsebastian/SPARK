using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Spark.Domain.Customers;

namespace Spark.Infrastructure.Customers;

/// <summary>Schema: CustomerPreferences(AccountId pk). Applied by assembly scan.</summary>
public sealed class PreferenceConfiguration : IEntityTypeConfiguration<Preference>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Preference> b)
    {
        ArgumentNullException.ThrowIfNull(b);
        b.ToTable("CustomerPreferences");
        b.HasKey(p => p.AccountId);
        b.Property(p => p.RoomTypes).HasMaxLength(200).IsRequired();
        b.Property(p => p.Styles).HasMaxLength(200).IsRequired();
        b.Property(p => p.Colors).HasMaxLength(200).IsRequired();
        b.Property(p => p.SpecialRequests).HasMaxLength(500);
    }
}
