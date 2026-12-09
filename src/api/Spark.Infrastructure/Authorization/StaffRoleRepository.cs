using Microsoft.EntityFrameworkCore;
using Spark.Application;
using Spark.Application.Authorization;
using Spark.Domain.Authorization;
using Spark.Infrastructure.Persistence;

namespace Spark.Infrastructure.Authorization;

/// <summary>EF Core staff repository; registered by the IApplicationService scan of Infrastructure.</summary>
public sealed class StaffRoleRepository(SparkDbContext db) : IStaffRepository, IApplicationService
{
    public Task<StaffUser?> FindByEmailAsync(string normalizedEmail, CancellationToken ct = default) =>
        db.Set<StaffUser>().FirstOrDefaultAsync(u => u.NormalizedEmail == normalizedEmail, ct);

    public Task<StaffUser?> FindByIdAsync(Guid id, CancellationToken ct = default) =>
        db.Set<StaffUser>().FirstOrDefaultAsync(u => u.Id == id, ct);

    public Task<StaffSession?> FindSessionAsync(string tokenHash, CancellationToken ct = default) =>
        db.Set<StaffSession>().FirstOrDefaultAsync(s => s.TokenHash == tokenHash, ct);

    public async Task AddSessionAsync(StaffSession session, CancellationToken ct = default)
    {
        db.Set<StaffSession>().Add(session);
        await db.SaveChangesAsync(ct);
    }

    public async Task SaveAsync(StaffUser user, CancellationToken ct = default)
    {
        if (db.Entry(user).State == EntityState.Detached) db.Set<StaffUser>().Update(user);
        await db.SaveChangesAsync(ct);
    }
}
