using Microsoft.EntityFrameworkCore;
using Spark.Application;
using Spark.Application.Identity;
using Spark.Domain.Identity;
using Spark.Infrastructure.Persistence;

namespace Spark.Infrastructure.Identity;

/// <summary>EF Core repository. Registered by the IApplicationService scan of the Infrastructure assembly.</summary>
public sealed class AccountRepository(SparkDbContext db) : IAccountRepository, IApplicationService
{
    public Task<Account?> FindByEmailAsync(string normalizedEmail, CancellationToken ct = default) =>
        db.Set<Account>().FirstOrDefaultAsync(a => a.NormalizedEmail == normalizedEmail, ct);

    public async Task AddRegistrationAsync(Account account, QueuedEmail verificationEmail, CancellationToken ct = default)
    {
        db.Set<Account>().Add(account);
        db.Set<QueuedEmail>().Add(verificationEmail);
        await db.SaveChangesAsync(ct); // one SaveChanges = one transaction: account and queued email together
    }

    public async Task SaveAsync(Account account, CancellationToken ct = default)
    {
        if (db.Entry(account).State == EntityState.Detached) db.Set<Account>().Update(account);
        await db.SaveChangesAsync(ct);
    }
}
