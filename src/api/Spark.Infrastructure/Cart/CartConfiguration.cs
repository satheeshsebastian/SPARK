using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Spark.Domain.Cart;

namespace Spark.Infrastructure.Cart;

/// <summary>Schema: CartLines, one row per package line in a customer's single cart.</summary>
public sealed class CartLineConfiguration : IEntityTypeConfiguration<CartLine>
{
    public void Configure(EntityTypeBuilder<CartLine> b)
    {
        b.ToTable("CartLines");
        b.HasKey(l => l.Id);
        b.Ignore(l => l.RoomTypes);
        b.Ignore(l => l.Areas);
        b.Ignore(l => l.AddOns);
        b.Property(l => l.HomeLabel).HasMaxLength(CartLine.MaxHomeLabelLength);
        b.Property(l => l.RecipientName).HasMaxLength(CartLine.MaxRecipientLength);
        b.Property(l => l.PackageName).HasMaxLength(CartLine.MaxPackageNameLength).IsRequired();
        b.Property(l => l.Season).HasMaxLength(30).IsRequired();
        b.Property(l => l.Scope).HasMaxLength(10).IsRequired();
        b.Property(l => l.RoomTypesJson).IsRequired();
        b.Property(l => l.AreasJson).IsRequired();
        b.Property(l => l.AddOnsJson).IsRequired();
        b.HasIndex(l => l.AccountId);
    }
}
