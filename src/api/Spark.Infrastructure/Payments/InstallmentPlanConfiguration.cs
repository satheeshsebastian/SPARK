using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Spark.Domain.Payments;

namespace Spark.Infrastructure.Payments;

/// <summary>
/// Schema: InstallmentPlans (one per confirmed installment order, unique OrderId; provider token only, no card columns; auto-renew consent
/// with timestamp and terms version), Installments (the schedule) and PastDueItems (the staff queue).
/// </summary>
public sealed class InstallmentPlanConfiguration : IEntityTypeConfiguration<InstallmentPlan>, IEntityTypeConfiguration<Installment>, IEntityTypeConfiguration<PastDueItem>
{
    public void Configure(EntityTypeBuilder<InstallmentPlan> b)
    {
        b.ToTable("InstallmentPlans");
        b.HasKey(p => p.Id);
        b.Property(p => p.OrderNumber).HasMaxLength(20).IsRequired();
        b.Property(p => p.PaymentMethodToken).HasMaxLength(InstallmentPlan.MaxTokenLength).IsRequired();
        b.Property(p => p.ConsentTermsVersion).HasMaxLength(20);
        b.Ignore(p => p.Next);
        b.Ignore(p => p.RenewalActive);
        b.HasMany(p => p.Installments).WithOne().HasForeignKey(i => i.PlanId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(p => p.Installments).UsePropertyAccessMode(PropertyAccessMode.Field);
        b.HasIndex(p => p.AccountId);
        b.HasIndex(p => p.OrderId).IsUnique();
    }

    public void Configure(EntityTypeBuilder<Installment> b)
    {
        b.ToTable("Installments");
        b.HasKey(i => i.Id);
        b.Property(i => i.Label).HasMaxLength(40).IsRequired();
        b.Property(i => i.Season).HasMaxLength(40).IsRequired();
        b.Property(i => i.Status).HasMaxLength(20).IsRequired();
        b.Property(i => i.FailureReason).HasMaxLength(Installment.MaxReasonLength);
        b.HasIndex(i => new { i.PlanId, i.Sequence }).IsUnique();
        b.HasIndex(i => new { i.Status, i.DueDate });
    }

    public void Configure(EntityTypeBuilder<PastDueItem> b)
    {
        b.ToTable("PastDueItems");
        b.HasKey(i => i.Id);
        b.Property(i => i.OrderNumber).HasMaxLength(20).IsRequired();
        b.Property(i => i.CustomerName).HasMaxLength(200).IsRequired();
        b.HasIndex(i => i.InstallmentId).IsUnique();
        b.HasIndex(i => i.LocationId);
    }
}
