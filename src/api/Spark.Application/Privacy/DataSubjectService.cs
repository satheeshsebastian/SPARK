using Spark.Domain.Privacy;

namespace Spark.Application.Privacy;

/// <summary>
/// EXTENSION HOOK (UC-023). A bounded context that holds personal data adds a NEW class implementing this interface and
/// <see cref="IApplicationService"/> (in Application or Infrastructure); the assembly scan registers it and the data subject
/// service then includes it in every export and erasure. No existing file needs editing. See docs/privacy-providers.md.
/// </summary>
public interface IDataSubjectProvider
{
    /// <summary>Stable section name in the export, e.g. <c>orders</c>. Must be unique across providers.</summary>
    string Section { get; }

    /// <summary>Erasure order; lower runs first. The account itself uses 1000, so dependants should stay below it.</summary>
    int ErasureOrder { get; }

    /// <summary>Returns only the given account's data (never anyone else's) as a JSON-serializable value, or null when none.</summary>
    Task<object?> ExportAsync(Guid accountId, CancellationToken ct = default);

    /// <summary>Returns a customer-facing reason when erasure must wait (e.g. open orders); null when erasure may proceed.</summary>
    Task<string?> GetErasureBlockerAsync(Guid accountId, CancellationToken ct = default);

    /// <summary>Deletes or anonymizes the account's data. Must be idempotent so a failed run can be retried.</summary>
    Task EraseAsync(Guid accountId, CancellationToken ct = default);
}

/// <summary>Persistence port for <see cref="DataSubjectRequest"/>.</summary>
public interface IDataSubjectRepository
{
    /// <summary>Stores a request.</summary>
    Task AddAsync(DataSubjectRequest request, CancellationToken ct = default);

    /// <summary>Finds a request only when it belongs to the subject key.</summary>
    Task<DataSubjectRequest?> FindAsync(Guid id, string subjectKey, CancellationToken ct = default);
}

/// <summary>Outcome of a privacy operation.</summary>
public enum PrivacyOutcome
{
    /// <summary>Done.</summary>
    Ok,

    /// <summary>Request not acceptable (missing confirmation).</summary>
    Invalid,

    /// <summary>Unknown request, or not the caller's.</summary>
    NotFound,

    /// <summary>Erasure postponed by a provider (e.g. open orders).</summary>
    Blocked,
}

/// <summary>Result wrapper.</summary>
public sealed record PrivacyResult<T>(PrivacyOutcome Outcome, T? Value = default, string? Message = null)
{
    /// <summary>Success.</summary>
    public static PrivacyResult<T> Ok(T value) => new(PrivacyOutcome.Ok, value);

    /// <summary>Failure.</summary>
    public static PrivacyResult<T> Fail(PrivacyOutcome outcome, string message) => new(outcome, default, message);
}

/// <summary>Public view of a request (contract identity v1 job).</summary>
public sealed record PrivacyRequestDto(Guid Id, string Kind, string Status, DateTimeOffset RequestedAt);

/// <summary>Export document: one section per provider.</summary>
public sealed record DataExportDto(Guid RequestId, DateTimeOffset GeneratedAt, IReadOnlyDictionary<string, object?> Sections);

/// <summary>Data export and account deletion for the signed-in customer (AC-103).</summary>
public interface IDataSubjectService
{
    /// <summary>Creates an export job for the account.</summary>
    Task<PrivacyRequestDto> RequestExportAsync(Guid accountId, CancellationToken ct = default);

    /// <summary>Builds the export of a job; NotFound unless the job belongs to the account.</summary>
    Task<PrivacyResult<DataExportDto>> GetExportAsync(Guid accountId, Guid requestId, CancellationToken ct = default);

    /// <summary>Erases the account's data across all providers once the customer has confirmed.</summary>
    Task<PrivacyResult<PrivacyRequestDto>> RequestDeleteAsync(Guid accountId, bool confirmed, CancellationToken ct = default);
}

/// <inheritdoc cref="IDataSubjectService"/>
public sealed class DataSubjectService : IDataSubjectService, IApplicationService
{
    private readonly IDataSubjectRepository _repo;
    private readonly IReadOnlyList<IDataSubjectProvider> _providers;
    private readonly TimeProvider _time;

    /// <summary>Creates the service. Deliberately takes no logger: nothing personal is written to logs.</summary>
    public DataSubjectService(IDataSubjectRepository repo, IEnumerable<IDataSubjectProvider> providers, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(repo);
        ArgumentNullException.ThrowIfNull(providers);
        _repo = repo;
        _providers = providers.ToList();
        _time = time ?? TimeProvider.System;
    }

    /// <inheritdoc />
    public async Task<PrivacyRequestDto> RequestExportAsync(Guid accountId, CancellationToken ct = default)
    {
        var req = DataSubjectRequest.Create(accountId, DataSubjectRequestKind.Export, _time.GetUtcNow());
        await _repo.AddAsync(req, ct);
        return ToDto(req);
    }

    /// <inheritdoc />
    public async Task<PrivacyResult<DataExportDto>> GetExportAsync(Guid accountId, Guid requestId, CancellationToken ct = default)
    {
        var req = await _repo.FindAsync(requestId, DataSubjectRequest.KeyFor(accountId), ct);
        if (req is null || req.Kind != DataSubjectRequestKind.Export)
            return PrivacyResult<DataExportDto>.Fail(PrivacyOutcome.NotFound, "Export not found.");

        var sections = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var p in _providers.OrderBy(p => p.Section, StringComparer.Ordinal))
            sections[p.Section] = await p.ExportAsync(accountId, ct);
        return PrivacyResult<DataExportDto>.Ok(new DataExportDto(req.Id, _time.GetUtcNow(), sections));
    }

    /// <inheritdoc />
    public async Task<PrivacyResult<PrivacyRequestDto>> RequestDeleteAsync(Guid accountId, bool confirmed, CancellationToken ct = default)
    {
        if (!confirmed)
            return PrivacyResult<PrivacyRequestDto>.Fail(PrivacyOutcome.Invalid, "Confirm that you understand and want to delete your account.");

        foreach (var p in _providers)
        {
            var blocker = await p.GetErasureBlockerAsync(accountId, ct);
            if (blocker is not null) return PrivacyResult<PrivacyRequestDto>.Fail(PrivacyOutcome.Blocked, blocker);
        }

        foreach (var p in _providers.OrderBy(p => p.ErasureOrder).ThenBy(p => p.Section, StringComparer.Ordinal))
            await p.EraseAsync(accountId, ct);

        var req = DataSubjectRequest.Create(accountId, DataSubjectRequestKind.Delete, _time.GetUtcNow());
        await _repo.AddAsync(req, ct);
        return PrivacyResult<PrivacyRequestDto>.Ok(ToDto(req));
    }

    private static PrivacyRequestDto ToDto(DataSubjectRequest r) =>
        new(r.Id, r.Kind == DataSubjectRequestKind.Export ? "export" : "delete", r.Status == DataSubjectRequestStatus.Ready ? "ready" : "completed", r.RequestedAt);
}
