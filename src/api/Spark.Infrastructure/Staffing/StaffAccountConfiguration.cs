using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Spark.Domain.Staffing;

namespace Spark.Infrastructure.Staffing;

/// <summary>Schema: StaffAccountEvents (append-only audit of staff account changes) and ChangeRequestDecisions (one per change request, unique).</summary>
public sealed class StaffAccountConfiguration : IEntityTypeConfiguration<StaffAccountEvent>, IEntityTypeConfiguration<ChangeRequestDecision>
{
    public void Configure(EntityTypeBuilder<StaffAccountEvent> b)
    {
        b.ToTable("StaffAccountEvents");
        b.HasKey(e => e.Id);
        b.Property(e => e.Action).HasMaxLength(20).IsRequired();
        b.Property(e => e.TargetRole).HasConversion<string>().HasMaxLength(30);
        b.HasIndex(e => e.TargetStaffId);
        b.HasIndex(e => new { e.LocationId, e.AtUtc });
    }

    public void Configure(EntityTypeBuilder<ChangeRequestDecision> b)
    {
        b.ToTable("ChangeRequestDecisions");
        b.HasKey(d => d.Id);
        b.Property(d => d.Outcome).HasMaxLength(10).IsRequired();
        b.Property(d => d.Reason).HasMaxLength(Spark.Domain.Orders.ChangeRequest.MaxReasonLength).IsRequired();
        b.HasIndex(d => d.ChangeRequestId).IsUnique();
    }
}
