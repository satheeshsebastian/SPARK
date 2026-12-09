using Spark.Domain.Plans;

namespace Spark.Application.Plans;

public enum SpecialtyOutcome { Ok, Invalid, NotFound }

public sealed record SpecialtyResult(
    SpecialtyOutcome Outcome,
    SpecialtyRequest? Request = null,
    IReadOnlyDictionary<string, string>? Errors = null);

/// <summary>A cost on a line that is not yet confirmed: shown "to be quoted" and excluded from the payable total (AC-045).</summary>
public sealed record UnconfirmedCost(Guid LineId, string Label, string Reason);

public interface ISpecialtyRequestRepository
{
    /// <summary>The plan line when it belongs to the account; otherwise null.</summary>
    Task<PlanLine?> FindOwnedLineAsync(Guid accountId, Guid planLineId, CancellationToken ct = default);
    Task AddAsync(SpecialtyRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<SpecialtyRequest>> ListAsync(Guid accountId, Guid planId, CancellationToken ct = default);
}

public interface ISpecialtyRequestService
{
    /// <summary>Attaches a request to the line and flags it CUSTOM_QUOTE (AC-044). Requires the cost acknowledgement (AC-045).</summary>
    Task<SpecialtyResult> SubmitAsync(Guid accountId, Guid? planLineId, string? requestType, string? description, bool acknowledged, CancellationToken ct = default);

    Task<IReadOnlyList<SpecialtyRequest>> ListAsync(Guid accountId, Guid planId, CancellationToken ct = default);

    /// <summary>One unconfirmed-cost entry per flagged line of the plan, for the cart, checkout and quote (AC-045).</summary>
    Task<IReadOnlyList<UnconfirmedCost>> UnconfirmedAsync(Guid accountId, Guid planId, CancellationToken ct = default);
}

/// <summary>Specialty requests and the custom-quote flag (UC-007; AC-044, AC-045). Always scoped to the authenticated account.</summary>
public sealed class SpecialtyRequestService : ISpecialtyRequestService, IApplicationService
{
    public const string UnconfirmedLabel = "specialty";
    public const string UnconfirmedReason = "custom quote";

    private readonly ISpecialtyRequestRepository _repo;
    private readonly TimeProvider _time;

    public SpecialtyRequestService(ISpecialtyRequestRepository repo, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(repo);
        _repo = repo;
        _time = time ?? TimeProvider.System;
    }

    public async Task<SpecialtyResult> SubmitAsync(Guid accountId, Guid? planLineId, string? requestType, string? description, bool acknowledged, CancellationToken ct = default)
    {
        var errors = new Dictionary<string, string>(SpecialtyRequest.Validate(requestType, description, acknowledged));
        if (planLineId is null || planLineId == Guid.Empty) errors["planLineId"] = "Choose a plan line.";
        if (errors.Count > 0) return new SpecialtyResult(SpecialtyOutcome.Invalid, Errors: errors);

        var line = await _repo.FindOwnedLineAsync(accountId, planLineId!.Value, ct);
        if (line is null) return new SpecialtyResult(SpecialtyOutcome.NotFound);

        var request = SpecialtyRequest.Create(accountId, line.PlanId, line.Id, requestType, description!, acknowledged, _time.GetUtcNow());
        await _repo.AddAsync(request, ct);
        return new SpecialtyResult(SpecialtyOutcome.Ok, request);
    }

    public Task<IReadOnlyList<SpecialtyRequest>> ListAsync(Guid accountId, Guid planId, CancellationToken ct = default) =>
        _repo.ListAsync(accountId, planId, ct);

    public async Task<IReadOnlyList<UnconfirmedCost>> UnconfirmedAsync(Guid accountId, Guid planId, CancellationToken ct = default) =>
        (await _repo.ListAsync(accountId, planId, ct))
            .Where(r => r.Status == SpecialtyRequest.CustomQuoteStatus)
            .Select(r => r.PlanLineId).Distinct()
            .Select(id => new UnconfirmedCost(id, UnconfirmedLabel, UnconfirmedReason)).ToList();
}
