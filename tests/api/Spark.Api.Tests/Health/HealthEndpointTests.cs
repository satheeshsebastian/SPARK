using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Spark.Application.Health;

namespace Spark.Api.Tests.Health;

/// <summary>
/// Provider-swappable factory: tests run on EF InMemory; SqlServer is exercised only for the unreachable path.
/// Real SQL Server connectivity (success path) is NOT verified here (needs a reachable server).
/// </summary>
public sealed class SparkApiFactory(string provider, string connectionString) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        builder.UseSetting("Database:Provider", provider);
        builder.UseSetting("ConnectionStrings:Spark", connectionString);
    }
}

public class HealthEndpointTests
{
    private static async Task<(HttpStatusCode, JsonElement, string)> GetHealth(WebApplicationFactory<Program> f)
    {
        var res = await f.CreateClient().GetAsync("/api/v1/health");
        var text = await res.Content.ReadAsStringAsync();
        return (res.StatusCode, JsonDocument.Parse(text).RootElement, text);
    }

    [Fact]
    public async Task GetHealth_WhenDatabaseReachable_ShouldReturn200WithSqlServerOk()
    {
        using var factory = new SparkApiFactory("InMemory", "health-inmemory");

        var (status, body, _) = await GetHealth(factory);

        status.Should().Be(HttpStatusCode.OK);
        body.GetProperty("status").GetString().Should().Be("ok");
        body.GetProperty("checks").GetProperty("sqlServer").GetString().Should().Be("ok");
    }

    [Fact]
    public async Task GetHealth_WhenSqlServerUnreachable_ShouldReturn503WithFailingCheckAndNoSecrets()
    {
        const string secret = "TopSecretPwd!42";
        using var factory = new SparkApiFactory("SqlServer",
            $"Server=127.0.0.1,1;Database=Spark;User Id=sa;Password={secret};TrustServerCertificate=True;Connect Timeout=1");

        var (status, body, text) = await GetHealth(factory);

        status.Should().Be(HttpStatusCode.ServiceUnavailable);
        body.GetProperty("status").GetString().Should().Be("degraded");
        body.GetProperty("checks").GetProperty("sqlServer").GetString().Should().Be("failing");
        text.Should().NotContain(secret).And.NotContain("127.0.0.1");
    }

    [Fact]
    public async Task GetHealth_WhenProbeThrows_ShouldReturn503()
    {
        var probe = Substitute.For<IDatabaseProbe>();
        probe.CheckAsync(Arg.Any<CancellationToken>()).Returns<Task<DatabaseProbeResult>>(_ => throw new InvalidOperationException("boom"));
        using var factory = new SparkApiFactory("InMemory", "health-throw");
        using var custom = factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddScoped(_ => probe)));

        var (status, body, _) = await GetHealth(custom);

        status.Should().Be(HttpStatusCode.ServiceUnavailable);
        body.GetProperty("checks").GetProperty("sqlServer").GetString().Should().Be("failing");
    }

    [Fact]
    public async Task GetHealth_WhenCalledWithoutCredentials_ShouldBeAnonymous()
    {
        using var factory = new SparkApiFactory("InMemory", "health-anon");

        var (status, _, _) = await GetHealth(factory);

        status.Should().Be(HttpStatusCode.OK);
    }
}
