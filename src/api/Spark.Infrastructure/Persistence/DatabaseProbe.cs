using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Spark.Application.Health;

namespace Spark.Infrastructure.Persistence;

/// <summary>Checks connectivity with a bounded timeout. Never exposes connection details.</summary>
public sealed class DatabaseProbe(SparkDbContext db) : IDatabaseProbe
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(3);

    public async Task<DatabaseProbeResult> CheckAsync(CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(Timeout);
        try
        {
            var ok = await db.Database.CanConnectAsync(cts.Token);
            return new DatabaseProbeResult(ok, sw.ElapsedMilliseconds);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return new DatabaseProbeResult(false, sw.ElapsedMilliseconds);
        }
    }
}
