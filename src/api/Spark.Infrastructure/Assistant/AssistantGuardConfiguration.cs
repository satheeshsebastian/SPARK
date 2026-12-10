using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Spark.Domain.Assistant;

namespace Spark.Infrastructure.Assistant;

/// <summary>Schema: AssistantHandoffs, the staff queue of conversations the assistant could not finish (indexed by location and status).</summary>
public sealed class AssistantGuardConfiguration : IEntityTypeConfiguration<AssistantHandoff>
{
    public void Configure(EntityTypeBuilder<AssistantHandoff> b)
    {
        b.ToTable("AssistantHandoffs");
        b.HasKey(h => h.Id);
        b.Property(h => h.Reference).HasMaxLength(20).IsRequired();
        b.Property(h => h.CustomerName).HasMaxLength(200).IsRequired();
        b.Property(h => h.LocationName).HasMaxLength(200);
        b.Property(h => h.Reason).HasMaxLength(20).IsRequired();
        b.Property(h => h.Summary).HasMaxLength(AssistantHandoff.MaxSummaryLength).IsRequired();
        b.Property(h => h.Note).HasMaxLength(AssistantHandoff.MaxNoteLength);
        b.Property(h => h.Status).HasMaxLength(20).IsRequired();
        b.HasIndex(h => h.Reference).IsUnique();
        b.HasIndex(h => new { h.LocationId, h.Status });
        b.HasIndex(h => h.SessionId);
    }
}
