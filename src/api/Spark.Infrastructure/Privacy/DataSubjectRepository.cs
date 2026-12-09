using Microsoft.EntityFrameworkCore;
using Spark.Application;
using Spark.Application.Privacy;
using Spark.Domain.Customers;
using Spark.Domain.Identity;
using Spark.Domain.Privacy;
using Spark.Infrastructure.Persistence;

namespace Spark.Infrastructure.Privacy;

/// <summary>EF Core repository for privacy requests; lookups always include the subject key.</summary>
public sealed class DataSubjectRepository(SparkDbContext db) : IDataSubjectRepository, IApplicationService
{
    /// <inheritdoc />
    public async Task AddAsync(DataSubjectRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        db.Set<DataSubjectRequest>().Add(request);
        await db.SaveChangesAsync(ct);
    }

    /// <inheritdoc />
    public Task<DataSubjectRequest?> FindAsync(Guid id, string subjectKey, CancellationToken ct = default) =>
        db.Set<DataSubjectRequest>().AsNoTracking().FirstOrDefaultAsync(r => r.Id == id && r.SubjectKey == subjectKey, ct);
}

/// <summary>Exports/erases the sign-in account (id, email, name, verification flag; never password or token hashes). Erased last.</summary>
public sealed class AccountDataProvider(SparkDbContext db) : IDataSubjectProvider, IApplicationService
{
    /// <inheritdoc />
    public string Section => "account";

    /// <inheritdoc />
    public int ErasureOrder => 1000;

    /// <inheritdoc />
    public async Task<object?> ExportAsync(Guid accountId, CancellationToken ct = default)
    {
        var a = await db.Set<Account>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == accountId, ct);
        return a is null ? null : new { a.Id, a.Email, a.Name, a.EmailVerified, a.CreatedAt };
    }

    /// <inheritdoc />
    public Task<string?> GetErasureBlockerAsync(Guid accountId, CancellationToken ct = default) => Task.FromResult<string?>(null);

    /// <inheritdoc />
    public async Task EraseAsync(Guid accountId, CancellationToken ct = default)
    {
        db.Set<QueuedEmail>().RemoveRange(await db.Set<QueuedEmail>().Where(e => e.AccountId == accountId).ToListAsync(ct));
        db.Set<Account>().RemoveRange(await db.Set<Account>().Where(a => a.Id == accountId).ToListAsync(ct));
        await db.SaveChangesAsync(ct);
    }
}

/// <summary>Exports/erases the contact profile.</summary>
public sealed class ProfileDataProvider(SparkDbContext db) : IDataSubjectProvider, IApplicationService
{
    /// <inheritdoc />
    public string Section => "profile";

    /// <inheritdoc />
    public int ErasureOrder => 100;

    /// <inheritdoc />
    public async Task<object?> ExportAsync(Guid accountId, CancellationToken ct = default)
    {
        var p = await db.Set<CustomerProfile>().AsNoTracking().FirstOrDefaultAsync(x => x.AccountId == accountId, ct);
        return p is null ? null : new { p.Name, p.Email, p.Phone, p.UpdatedAt };
    }

    /// <inheritdoc />
    public Task<string?> GetErasureBlockerAsync(Guid accountId, CancellationToken ct = default) => Task.FromResult<string?>(null);

    /// <inheritdoc />
    public async Task EraseAsync(Guid accountId, CancellationToken ct = default)
    {
        db.Set<CustomerProfile>().RemoveRange(await db.Set<CustomerProfile>().Where(p => p.AccountId == accountId).ToListAsync(ct));
        await db.SaveChangesAsync(ct);
    }
}

/// <summary>Exports/erases saved homes.</summary>
public sealed class HomesDataProvider(SparkDbContext db) : IDataSubjectProvider, IApplicationService
{
    /// <inheritdoc />
    public string Section => "homes";

    /// <inheritdoc />
    public int ErasureOrder => 100;

    /// <inheritdoc />
    public async Task<object?> ExportAsync(Guid accountId, CancellationToken ct = default)
    {
        var homes = await db.Set<CustomerHome>().AsNoTracking().Where(h => h.AccountId == accountId).ToListAsync(ct);
        return homes.OrderBy(h => h.CreatedAt).ThenBy(h => h.Id)
            .Select(h => new { h.Id, h.Nickname, h.Street, h.City, h.State, h.Zip, h.Country, homeType = h.HomeType.ToString(), h.SizeSqFt, h.Notes, h.CreatedAt })
            .ToList();
    }

    /// <inheritdoc />
    public Task<string?> GetErasureBlockerAsync(Guid accountId, CancellationToken ct = default) => Task.FromResult<string?>(null);

    /// <inheritdoc />
    public async Task EraseAsync(Guid accountId, CancellationToken ct = default)
    {
        db.Set<CustomerHome>().RemoveRange(await db.Set<CustomerHome>().Where(h => h.AccountId == accountId).ToListAsync(ct));
        await db.SaveChangesAsync(ct);
    }
}

/// <summary>Exports/erases decorating preferences.</summary>
public sealed class PreferencesDataProvider(SparkDbContext db) : IDataSubjectProvider, IApplicationService
{
    /// <inheritdoc />
    public string Section => "preferences";

    /// <inheritdoc />
    public int ErasureOrder => 100;

    /// <inheritdoc />
    public async Task<object?> ExportAsync(Guid accountId, CancellationToken ct = default)
    {
        var p = await db.Set<Preference>().AsNoTracking().FirstOrDefaultAsync(x => x.AccountId == accountId, ct);
        return p is null ? null : new
        {
            roomTypes = Preference.Split(p.RoomTypes), styles = Preference.Split(p.Styles), colors = Preference.Split(p.Colors), p.SpecialRequests, p.UpdatedAt,
        };
    }

    /// <inheritdoc />
    public Task<string?> GetErasureBlockerAsync(Guid accountId, CancellationToken ct = default) => Task.FromResult<string?>(null);

    /// <inheritdoc />
    public async Task EraseAsync(Guid accountId, CancellationToken ct = default)
    {
        db.Set<Preference>().RemoveRange(await db.Set<Preference>().Where(p => p.AccountId == accountId).ToListAsync(ct));
        await db.SaveChangesAsync(ct);
    }
}
