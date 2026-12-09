using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Spark.Application;
using Spark.Application.Health;
using Spark.Infrastructure.Persistence;

namespace Spark.Infrastructure;

public static class InfrastructureRegistration
{
    /// <summary>
    /// Registers <see cref="SparkDbContext"/>. Provider is swappable via <c>Database:Provider</c>:
    /// <c>SqlServer</c> (default, production), <c>InMemory</c> (tests/dev). Connection string: <c>ConnectionStrings:Spark</c>.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        var provider = config["Database:Provider"] ?? "SqlServer";
        var cs = config.GetConnectionString("Spark");
        services.AddDbContext<SparkDbContext>(o =>
        {
            switch (provider.ToLowerInvariant())
            {
                case "sqlserver":
                    o.UseSqlServer(cs ?? throw new InvalidOperationException("ConnectionStrings:Spark is not configured."));
                    break;
                case "inmemory":
                    o.UseInMemoryDatabase(cs ?? "spark");
                    break;
                default:
                    throw new InvalidOperationException($"Unknown Database:Provider '{provider}'.");
            }
        });
        services.AddScoped<IDatabaseProbe, DatabaseProbe>();
        // Convention scan of Infrastructure: repositories implement IApplicationService (additive, US-002).
        services.AddApplicationServices(typeof(InfrastructureRegistration).Assembly);
        return services;
    }
}

