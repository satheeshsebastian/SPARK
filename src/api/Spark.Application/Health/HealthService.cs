namespace Spark.Application.Health;

public sealed record HealthReport(string Status, IReadOnlyDictionary<string, string> Checks, IReadOnlyDictionary<string, long> DurationsMs)
{
    public bool IsHealthy => Status == "ok";
}

public interface IHealthService
{
    Task<HealthReport> GetAsync(CancellationToken cancellationToken);
}

public sealed class HealthService(IDatabaseProbe probe) : IHealthService, IApplicationService
{
    public async Task<HealthReport> GetAsync(CancellationToken cancellationToken)
    {
        DatabaseProbeResult result;
        try { result = await probe.CheckAsync(cancellationToken); }
        catch (Exception) when (!cancellationToken.IsCancellationRequested) { result = new(false, 0); }

        return new HealthReport(
            result.Reachable ? "ok" : "degraded",
            new Dictionary<string, string> { ["sqlServer"] = result.Reachable ? "ok" : "failing" },
            new Dictionary<string, long> { ["sqlServer"] = result.DurationMs });
    }
}
