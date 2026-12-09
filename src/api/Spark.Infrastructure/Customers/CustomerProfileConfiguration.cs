using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Spark.Domain.Customers;

namespace Spark.Infrastructure.Customers;

/// <summary>Schema: CustomerProfiles(AccountId pk) and CustomerHomes(Id pk, AccountId indexed). Applied by assembly scan.</summary>
public sealed class CustomerProfileConfiguration : IEntityTypeConfiguration<CustomerProfile>, IEntityTypeConfiguration<CustomerHome>
{
    public void Configure(EntityTypeBuilder<CustomerProfile> b)
    {
        b.ToTable("CustomerProfiles");
        b.HasKey(p => p.AccountId);
        b.Property(p => p.Name).HasMaxLength(100).IsRequired();
        b.Property(p => p.Email).HasMaxLength(254).IsRequired();
        b.Property(p => p.Phone).HasMaxLength(25);
    }

    public void Configure(EntityTypeBuilder<CustomerHome> b)
    {
        b.ToTable("CustomerHomes");
        b.HasKey(h => h.Id);
        b.HasIndex(h => h.AccountId);
        b.Property(h => h.Nickname).HasMaxLength(60);
        b.Property(h => h.Street).HasMaxLength(150).IsRequired();
        b.Property(h => h.City).HasMaxLength(80).IsRequired();
        b.Property(h => h.State).HasMaxLength(2).IsRequired();
        b.Property(h => h.Zip).HasMaxLength(10).IsRequired();
        b.Property(h => h.Country).HasMaxLength(2).IsRequired();
        b.Property(h => h.Notes).HasMaxLength(500);
        b.Property(h => h.HomeType).HasConversion<int>();
    }
}
