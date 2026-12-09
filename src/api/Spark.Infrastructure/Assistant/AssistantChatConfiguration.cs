using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Spark.Domain.Assistant;

namespace Spark.Infrastructure.Assistant;

/// <summary>Schema: AssistantSessions, one row per chat session.</summary>
public sealed class AssistantSessionConfiguration : IEntityTypeConfiguration<AssistantSession>
{
    public void Configure(EntityTypeBuilder<AssistantSession> b)
    {
        b.ToTable("AssistantSessions");
        b.HasKey(s => s.Id);
        b.Property(s => s.PendingSuggestionJson).HasMaxLength(AssistantSession.MaxJsonLength);
        b.HasIndex(s => s.AccountId);
    }
}

/// <summary>Schema: AssistantMessages, the redacted transcript of a session.</summary>
public sealed class AssistantMessageConfiguration : IEntityTypeConfiguration<AssistantMessage>
{
    public void Configure(EntityTypeBuilder<AssistantMessage> b)
    {
        b.ToTable("AssistantMessages");
        b.HasKey(m => m.Id);
        b.Property(m => m.Role).HasMaxLength(20).IsRequired();
        b.Property(m => m.Text).HasMaxLength(AssistantMessage.MaxTextLength * 4).IsRequired();
        b.Property(m => m.SuggestionJson).HasMaxLength(AssistantSession.MaxJsonLength);
        b.HasIndex(m => m.SessionId);
    }
}
