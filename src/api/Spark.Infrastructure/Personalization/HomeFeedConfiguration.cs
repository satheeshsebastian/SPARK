using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Spark.Domain.Personalization;

namespace Spark.Infrastructure.Personalization;

/// <summary>Schema: HomeFeedVisits, one row per customer account.</summary>
public sealed class HomeFeedConfiguration : IEntityTypeConfiguration<HomeFeedVisit>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<HomeFeedVisit> b)
    {
        b.ToTable("HomeFeedVisits");
        b.HasKey(v => v.AccountId);
        b.Property(v => v.AccountId).ValueGeneratedNever();
    }
}
