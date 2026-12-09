using Microsoft.EntityFrameworkCore;
using Spark.Application;
using Spark.Application.Assistant;
using Spark.Domain.Assistant;
using Spark.Infrastructure.Persistence;

namespace Spark.Infrastructure.Assistant;

/// <summary>EF Core assistant repository; sessions are always read scoped to the owning account. Registered by the IApplicationService scan.</summary>
public sealed class AssistantChatRepository(SparkDbContext db) : IAssistantChatRepository, IApplicationService
{
    public async Task AddSessionAsync(AssistantSession session, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        db.Set<AssistantSession>().Add(session);
        await db.SaveChangesAsync(ct);
    }

    public Task<AssistantSession?> FindSessionAsync(Guid accountId, Guid sessionId, CancellationToken ct = default) =>
        db.Set<AssistantSession>().FirstOrDefaultAsync(s => s.Id == sessionId && s.AccountId == accountId, ct);

    public async Task SaveTurnAsync(AssistantSession session, IReadOnlyList<AssistantMessage> messages, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(messages);
        db.Set<AssistantMessage>().AddRange(messages);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<AssistantMessage>> ListMessagesAsync(Guid sessionId, CancellationToken ct = default) =>
        (await db.Set<AssistantMessage>().AsNoTracking().Where(m => m.SessionId == sessionId).ToListAsync(ct))
            .OrderBy(m => m.CreatedUtc).ThenBy(m => m.Role == AssistantMessage.CustomerRole ? 0 : 1).ToList();
}
