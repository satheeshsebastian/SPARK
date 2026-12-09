using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Spark.Domain.Gifts;

namespace Spark.Infrastructure.Gifts;

/// <summary>Schema: Gifts, one row per package gift with its package selection, recipient, send date and accepted terms.</summary>
public sealed class GiftConfiguration : IEntityTypeConfiguration<Gift>
{
    public void Configure(EntityTypeBuilder<Gift> b)
    {
        b.ToTable("Gifts");
        b.HasKey(g => g.Id);
        b.Ignore(g => g.RoomTypes);
        b.Ignore(g => g.Areas);
        b.Ignore(g => g.AddOns);
        b.Property(g => g.Token).HasMaxLength(64).IsRequired();
        b.Property(g => g.RecipientEmail).HasMaxLength(Gift.MaxEmailLength).IsRequired();
        b.Property(g => g.RecipientName).HasMaxLength(Gift.MaxRecipientNameLength);
        b.Property(g => g.Message).HasMaxLength(Gift.MaxMessageLength);
        b.Property(g => g.PackageName).HasMaxLength(200).IsRequired();
        b.Property(g => g.Season).HasMaxLength(30).IsRequired();
        b.Property(g => g.Scope).HasMaxLength(10).IsRequired();
        b.Property(g => g.Status).HasMaxLength(20).IsRequired();
        b.Property(g => g.RoomTypesJson).IsRequired();
        b.Property(g => g.AreasJson).IsRequired();
        b.Property(g => g.AddOnsJson).IsRequired();
        b.HasIndex(g => g.Token).IsUnique();
        b.HasIndex(g => g.AccountId);
        b.HasIndex(g => new { g.Status, g.SendDate });
    }
}
