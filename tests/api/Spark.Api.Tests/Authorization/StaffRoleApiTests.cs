using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Spark.Api.Authorization;
using Spark.Api.Tests.Health;
using Spark.Application.Identity;
using Spark.Domain.Authorization;
using Spark.Infrastructure.Persistence;

namespace Spark.Api.Tests.Authorization;

public sealed class CapturingLoggerProvider : ILoggerProvider
{
    public List<(LogLevel Level, string Message)> Entries { get; } = [];
    public ILogger CreateLogger(string categoryName) => new Capture(this, categoryName);
    public void Dispose() { }

    private sealed class Capture(CapturingLoggerProvider owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (category == "Spark.StaffAuthorization") lock (owner.Entries) owner.Entries.Add((logLevel, formatter(state, exception)));
        }
    }
}

/// <summary>Adds probe staff endpoints (refund, price, package, discount, loyalty, orders) behind the same guard the real /api/v1 group uses.</summary>
internal sealed class ProbeStartupFilter : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.UseRouting();
        app.UseEndpoints(e =>
        {
            var g = e.MapGroup("/api/v1");
            g.ApplyStaffGuard();
            g.MapPost("/staff/orders/{id}/refunds", (string id) => Results.Ok(new { refunded = id }));
            g.MapPut("/staff/pricing/items/{id}", (string id) => Results.Ok(new { changed = id }));
            g.MapPut("/staff/packages/{id}", (string id) => Results.Ok(new { changed = id }));
            g.MapPost("/staff/discounts", () => Results.Ok(new { changed = "discount" }));
            g.MapPatch("/staff/loyalty/rules", () => Results.Ok(new { changed = "loyalty" }));
            g.MapGet("/staff/locations/{locationId}/bookings", (string locationId) => Results.Ok(new { secret = "booking-data", locationId }));
            g.MapGet("/staff/orders", () => Results.Ok(new { secret = "order-data" }));
        });
        next(app);
    };
}

public class StaffRoleApiTests
{
    private const string Password = "Correct-Horse-9";
    private static readonly Guid Dallas = Guid.NewGuid();
    private static readonly Guid Atlanta = Guid.NewGuid();

    private static (WebApplicationFactoryHolder, CapturingLoggerProvider) NewApp()
    {
        var logs = new CapturingLoggerProvider();
        var f = new SparkApiFactory("InMemory", "staff-" + Guid.NewGuid());
        var custom = f.WithWebHostBuilder(b =>
        {
            b.ConfigureLogging(l => l.AddProvider(logs));
            b.ConfigureServices(s => s.AddSingleton<IStartupFilter, ProbeStartupFilter>());
        });
        return (new WebApplicationFactoryHolder(f, custom), logs);
    }

    private sealed record WebApplicationFactoryHolder(SparkApiFactory Root, Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> App) : IDisposable
    {
        public void Dispose() { App.Dispose(); Root.Dispose(); }
    }

    private static string Seed(WebApplicationFactoryHolder app, StaffRole role, string email, params Guid[] locations)
    {
        using var scope = app.App.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
        db.Set<StaffUser>().Add(StaffUser.Create(email, "Test Staff", hasher.Hash(Password), role, locations));
        db.SaveChanges();
        return email;
    }

    private static async Task<HttpClient> SignedIn(WebApplicationFactoryHolder app, string email)
    {
        var c = app.App.CreateClient();
        var res = await c.PostAsJsonAsync("/api/v1/staff/auth/signin", new { email, password = Password });
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var token = JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement.GetProperty("accessToken").GetString();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return c;
    }

    private static async Task<HttpClient> CustomerSignedIn(WebApplicationFactoryHolder app)
    {
        var c = app.App.CreateClient();
        var email = $"cust-{Guid.NewGuid():N}@example.com";
        await c.PostAsJsonAsync("/api/v1/auth/register", new { email, password = Password, name = "Jordan" });
        var res = await c.PostAsJsonAsync("/api/v1/auth/signin", new { email, password = Password });
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var token = JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement.GetProperty("accessToken").GetString();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return c;
    }

    // ---- AC-005 -------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("GET", "/api/v1/staff/me")]
    [InlineData("GET", "/api/v1/staff/roles")]
    [InlineData("GET", "/api/v1/staff/orders")]
    [InlineData("POST", "/api/v1/staff/orders/1/refunds")]
    [InlineData("GET", "/api/v1/staff/locations/" + "00000000-0000-0000-0000-000000000001" + "/bookings")]
    [InlineData("GET", "/API/V1/STAFF/ORDERS")]
    public async Task StaffEndpoints_WhenCustomerToken_ShouldReturn403WithNoStaffData(string method, string path)
    {
        var (app, _) = NewApp();
        using var _a = app;
        var customer = await CustomerSignedIn(app);

        var res = await customer.SendAsync(new HttpRequestMessage(new HttpMethod(method), path));
        var body = await res.Content.ReadAsStringAsync();

        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        body.Should().NotContain("order-data").And.NotContain("booking-data").And.NotContain("refunded").And.NotContain("rows");
        JsonDocument.Parse(body).RootElement.GetProperty("code").GetString().Should().Be("FORBIDDEN");
    }

    [Fact]
    public async Task StaffEndpoints_WhenUnknownOrMalformedToken_ShouldReturn403AndWhenNoTokenShouldReturn401()
    {
        var (app, _) = NewApp();
        using var _a = app;
        var c = app.App.CreateClient();
        (await c.GetAsync("/api/v1/staff/orders")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "not-a-real-token");
        (await c.GetAsync("/api/v1/staff/orders")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var c2 = app.App.CreateClient();
        c2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", "abc");
        (await c2.GetAsync("/api/v1/staff/orders")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task StaffSignIn_WhenCustomerCredentials_ShouldReturnGeneric401()
    {
        var (app, _) = NewApp();
        using var _a = app;
        var c = app.App.CreateClient();
        var email = $"cust-{Guid.NewGuid():N}@example.com";
        await c.PostAsJsonAsync("/api/v1/auth/register", new { email, password = Password, name = "Jordan" });

        var res = await c.PostAsJsonAsync("/api/v1/staff/auth/signin", new { email, password = Password });

        res.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await res.Content.ReadAsStringAsync()).Should().Contain("Sign-in failed").And.NotContain("accessToken");
    }

    [Fact]
    public async Task CustomerRoutes_ShouldStayOutsideTheStaffGuard()
    {
        var (app, _) = NewApp();
        using var _a = app;
        (await app.App.CreateClient().GetAsync("/api/v1/health")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    // ---- Staff sign-in -----------------------------------------------------------------------------------------

    [Fact]
    public async Task StaffSignIn_WhenValid_ShouldReturnTokenRolesAndLocations()
    {
        var (app, _) = NewApp();
        using var _a = app;
        Seed(app, StaffRole.LocationAdmin, "admin@spark.example", Dallas, Atlanta);

        var res = await app.App.CreateClient().PostAsJsonAsync("/api/v1/staff/auth/signin", new { email = "Admin@Spark.example", password = Password });
        var body = JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement;

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        body.GetProperty("accessToken").GetString().Should().NotBeNullOrEmpty();
        body.GetProperty("roles")[0].GetString().Should().Be("LOCATION_ADMIN");
        body.GetProperty("locationIds").GetArrayLength().Should().Be(2);
    }

    [Fact]
    public async Task StaffSignIn_WhenWrongPasswordUnknownEmailOrNullBody_ShouldReturnIdentical401()
    {
        var (app, _) = NewApp();
        using var _a = app;
        Seed(app, StaffRole.CentralAdmin, "central@spark.example");
        var c = app.App.CreateClient();

        var r1 = await c.PostAsJsonAsync("/api/v1/staff/auth/signin", new { email = "central@spark.example", password = "wrong-password-1!" });
        var r2 = await c.PostAsJsonAsync("/api/v1/staff/auth/signin", new { email = "nobody@spark.example", password = "wrong-password-1!" });
        var r3 = await c.PostAsync("/api/v1/staff/auth/signin", new StringContent("null", System.Text.Encoding.UTF8, "application/json"));

        foreach (var r in new[] { r1, r2, r3 }) r.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await r1.Content.ReadAsStringAsync()).Should().Be(await r2.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task StaffMe_WhenStaffToken_ShouldReturnRoleAndLocations()
    {
        var (app, _) = NewApp();
        using var _a = app;
        Seed(app, StaffRole.LocationCrewManager, "crew@spark.example", Dallas);
        var c = await SignedIn(app, "crew@spark.example");

        var res = await c.GetAsync("/api/v1/staff/me");
        var body = JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement;

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        body.GetProperty("roles")[0].GetString().Should().Be("LOCATION_CREW_MANAGER");
        body.GetProperty("locationIds")[0].GetGuid().Should().Be(Dallas);
    }

    // ---- AC-006 -------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("POST", "/api/v1/staff/orders/42/refunds", "IssueRefunds")]
    [InlineData("PUT", "/api/v1/staff/pricing/items/3", "ChangePrices")]
    [InlineData("PUT", "/api/v1/staff/packages/7", "ChangePackages")]
    [InlineData("POST", "/api/v1/staff/discounts", "ChangeDiscountLoyaltyRules")]
    [InlineData("PATCH", "/api/v1/staff/loyalty/rules", "ChangeDiscountLoyaltyRules")]
    public async Task RestrictedActions_WhenCrewManager_ShouldReturn403AndLogDenial(string method, string path, string permission)
    {
        var (app, logs) = NewApp();
        using var _a = app;
        Seed(app, StaffRole.LocationCrewManager, "crew@spark.example", Dallas);
        var c = await SignedIn(app, "crew@spark.example");

        var res = await c.SendAsync(new HttpRequestMessage(new HttpMethod(method), path));
        var body = await res.Content.ReadAsStringAsync();

        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        body.Should().NotContain("refunded").And.NotContain("changed");
        var denial = logs.Entries.Should().ContainSingle(e => e.Level == LogLevel.Warning).Subject.Message;
        denial.Should().Contain("DeniedRole").And.Contain(permission).And.Contain("LOCATION_CREW_MANAGER").And.Contain(path);
        denial.Should().NotContain("crew@spark.example").And.NotContain(Password);
    }

    [Fact]
    public async Task RestrictedActions_WhenCentralAdmin_ShouldSucceed_AndLocationAdminCanRefundButNotChangePrices()
    {
        var (app, _) = NewApp();
        using var _a = app;
        Seed(app, StaffRole.CentralAdmin, "central@spark.example");
        Seed(app, StaffRole.LocationAdmin, "admin@spark.example", Dallas);
        var central = await SignedIn(app, "central@spark.example");
        var admin = await SignedIn(app, "admin@spark.example");

        (await central.PutAsync("/api/v1/staff/pricing/items/3", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await central.PostAsync("/api/v1/staff/orders/1/refunds", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await admin.PostAsync("/api/v1/staff/orders/1/refunds", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await admin.PutAsync("/api/v1/staff/pricing/items/3", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task OrdinaryStaffRead_WhenCrewManager_ShouldSucceed()
    {
        var (app, _) = NewApp();
        using var _a = app;
        Seed(app, StaffRole.LocationCrewManager, "crew@spark.example", Dallas);
        var c = await SignedIn(app, "crew@spark.example");

        (await c.GetAsync("/api/v1/staff/orders")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task LocationScope_WhenOtherLocation_ShouldReturn403AndLogDeniedLocation()
    {
        var (app, logs) = NewApp();
        using var _a = app;
        Seed(app, StaffRole.LocationAdmin, "admin@spark.example", Dallas);
        Seed(app, StaffRole.CentralAdmin, "central@spark.example");
        var admin = await SignedIn(app, "admin@spark.example");
        var central = await SignedIn(app, "central@spark.example");

        (await admin.GetAsync($"/api/v1/staff/locations/{Dallas}/bookings")).StatusCode.Should().Be(HttpStatusCode.OK);
        var denied = await admin.GetAsync($"/api/v1/staff/locations/{Atlanta}/bookings");
        (await central.GetAsync($"/api/v1/staff/locations/{Atlanta}/bookings")).StatusCode.Should().Be(HttpStatusCode.OK);

        denied.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await denied.Content.ReadAsStringAsync()).Should().NotContain("booking-data");
        logs.Entries.Should().ContainSingle(e => e.Message.Contains("DeniedLocation"));
    }

    [Fact]
    public async Task Roles_WhenCentralAdmin_ShouldReturnMatrixAndWhenOtherStaffShouldReturn403()
    {
        var (app, _) = NewApp();
        using var _a = app;
        Seed(app, StaffRole.CentralAdmin, "central@spark.example");
        Seed(app, StaffRole.LocationAdmin, "admin@spark.example", Dallas);
        var central = await SignedIn(app, "central@spark.example");
        var admin = await SignedIn(app, "admin@spark.example");

        var ok = await central.GetAsync("/api/v1/staff/roles");
        var rows = JsonDocument.Parse(await ok.Content.ReadAsStringAsync()).RootElement.GetProperty("rows");
        var prices = rows.EnumerateArray().Single(r => r.GetProperty("permission").GetString()!.StartsWith("Change prices"));

        ok.StatusCode.Should().Be(HttpStatusCode.OK);
        rows.GetArrayLength().Should().Be(9);
        prices.GetProperty("crewManager").GetBoolean().Should().BeFalse();
        prices.GetProperty("locationAdmin").GetBoolean().Should().BeFalse();
        prices.GetProperty("centralAdmin").GetBoolean().Should().BeTrue();
        (await admin.GetAsync("/api/v1/staff/roles")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ExpiredStaffSession_ShouldReturn401()
    {
        var (app, _) = NewApp();
        using var _a = app;
        Seed(app, StaffRole.CentralAdmin, "central@spark.example");
        var c = await SignedIn(app, "central@spark.example");
        using (var scope = app.App.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
            var s = db.Set<StaffSession>().Single();
            db.Entry(s).Property(x => x.ExpiresAt).CurrentValue = DateTimeOffset.UtcNow.AddMinutes(-1);
            db.SaveChanges();
        }

        (await c.GetAsync("/api/v1/staff/me")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
