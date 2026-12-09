using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Spark.Domain.Plans;

namespace Spark.Infrastructure.Plans;

/// <summary>Schema: SpecialtyRequests, many per plan line, indexed by owning account and plan.</summary>
public sealed class SpecialtyRequestConfiguration : IEntityTypeConfiguration<SpecialtyRequest>
{
    public void Configure(EntityTypeBuilder<SpecialtyRequest> b)
    {
        b.ToTable("SpecialtyRequests");
        b.HasKey(r => r.Id);
        b.Property(r => r.RequestType).HasMaxLength(100).IsRequired();
        b.Property(r => r.Description).HasMaxLength(SpecialtyRequest.MaxDescriptionLength).IsRequired();
        b.Property(r => r.Status).HasMaxLength(30).IsRequired();
        b.HasIndex(r => new { r.AccountId, r.PlanId });
        b.HasIndex(r => r.PlanLineId);
    }
}
