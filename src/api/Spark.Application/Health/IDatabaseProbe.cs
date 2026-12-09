namespace Spark.Application.Health;

/// <summary>Probe for SQL Server connectivity (implemented in Infrastructure).</summary>
public interface IDatabaseProbe
{
    Task<DatabaseProbeResult> CheckAsync(CancellationToken cancellationToken);
}

public sealed record DatabaseProbeResult(bool Reachable, long DurationMs);
