using Spark.Api.Endpoints;
using Spark.Application.Health;

namespace Spark.Api.Health;

/// <summary>GET /api/v1/health (contract: platform v1). Body carries no secrets; 503 when SQL Server is unreachable.</summary>
public sealed class HealthEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapGet("/health", async (IHealthService health, CancellationToken ct) =>
        {
            var r = await health.GetAsync(ct);
            var body = new
            {
                status = r.Status,
                checks = r.Checks,
                durationsMs = r.DurationsMs,
                version = typeof(HealthEndpoints).Assembly.GetName().Version?.ToString(3)
            };
            return Results.Json(body, statusCode: r.IsHealthy ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable);
        }).AllowAnonymous();
    }
}
