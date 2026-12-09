using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Spark.Api.Tests.Health;
using Spark.Domain.AdminCatalog;
using Spark.Domain.Packages;
using Spark.Infrastructure.Persistence;

namespace Spark.Api.Tests.Plans;

public class SpecialtyRequestApiTests
{
    private const string Password = "Correct-Horse-9";
    private const string Desc = "12-ft tree in the entry hall, plus ribbon on the stair railing.";

    private static SparkApiFactory NewApp() => new("InMemory", "specialty-" + Guid.NewGuid());

    private static async Task<JsonElement> Json(HttpResponseMessage r) => JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;

    private static async Task<HttpClient> Customer(SparkApiFactory f)
    {
        var c = f.CreateClient();
        var email = $"api-{Guid.NewGuid():N}@example.com";
        (await c.PostAsJsonAsync("/api/v1/auth/register", new { email, password = Password, name = "Jordan Rivera" })).StatusCode.Should().Be(HttpStatusCode.Accepted);
        var res = await c.PostAsJsonAsync("/api/v1/auth/signin", new { email, password = Password });
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await Json(res)).GetProperty("refreshToken").GetString());
        return c;
    }

    /// <summary>Creates one real plan line through the plan-line API and returns its id.</summary>
    private static async Task<Guid> AddLine(SparkApiFactory app, HttpClient c, Guid plan)
    {
        var home = await c.PostAsJsonAsync("/api/v1/me/homes", new
        {
            nickname = "Home", street = "412 Maple St", city = "Plano", state = "TX", zip = "75074", country = "US", homeType = "single-family", sizeSqFt = 2400,
        });
        var homeId = (await Json(home)).GetProperty("id").GetGuid();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var season = Season.Create("Fall", 2026, today.AddDays(-10), today.AddDays(30), today.AddDays(31), today.AddDays(60));
        var pkg = Package.Create("Fall Cozy Home", "Fall", 3, 8, season.Id, "Cozy", "https://cdn.example.com/p.jpg", "Porch");
        pkg.Publish();
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
            db.Set<Season>().Add(season);
            db.Set<Package>().Add(pkg);
            db.SaveChanges();
        }
        var res = await c.PostAsJsonAsync($"/api/v1/me/plans/{plan}/lines", new { homeId, selections = new[] { new { season = "Fall", year = 2026, packageId = pkg.Id } } });
        res.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await Json(res)).GetProperty("lines")[0].GetProperty("id").GetGuid();
    }

    // ---- AC-044 ----
    [Fact]
    public async Task Submit_WhenValid_ShouldFlagLineCustomQuoteAndAttachRequest()
    {
        using var app = NewApp();
        var c = await Customer(app);
        var plan = Guid.NewGuid();
        var line = await AddLine(app, c, plan);

        var res = await c.PostAsJsonAsync("/api/v1/me/specialty-requests", new { planLineId = line, requestType = "Tall tree (over 9 ft)", description = Desc, acknowledged = true });

        res.StatusCode.Should().Be(HttpStatusCode.Created);
        var j = await Json(res);
        j.GetProperty("planLineId").GetGuid().Should().Be(line);
        j.GetProperty("status").GetString().Should().Be("CUSTOM_QUOTE");
        j.GetProperty("description").GetString().Should().Be(Desc);

        var list = await Json(await c.GetAsync($"/api/v1/me/plans/{plan}/specialty-requests"));
        list.GetProperty("requests").GetArrayLength().Should().Be(1);
        list.GetProperty("requests")[0].GetProperty("planLineId").GetGuid().Should().Be(line);
    }

    // ---- AC-045 ----
    [Fact]
    public async Task List_WhenLineFlagged_ShouldReportCostAsUnconfirmedToBeQuoted()
    {
        using var app = NewApp();
        var c = await Customer(app);
        var plan = Guid.NewGuid();
        var line = await AddLine(app, c, plan);
        await c.PostAsJsonAsync("/api/v1/me/specialty-requests", new { planLineId = line, description = Desc, acknowledged = true });
        await c.PostAsJsonAsync("/api/v1/me/specialty-requests", new { planLineId = line, description = Desc + " Again.", acknowledged = true });

        var j = await Json(await c.GetAsync($"/api/v1/me/plans/{plan}/specialty-requests"));

        var u = j.GetProperty("unconfirmed");
        u.GetArrayLength().Should().Be(1);
        u[0].GetProperty("lineId").GetGuid().Should().Be(line);
        u[0].GetProperty("label").GetString().Should().Be("specialty");
        u[0].GetProperty("reason").GetString().Should().Be("custom quote");
    }

    [Fact]
    public async Task Submit_WhenNotAcknowledged_ShouldReturn400AndNotSave()
    {
        using var app = NewApp();
        var c = await Customer(app);
        var plan = Guid.NewGuid();
        var line = await AddLine(app, c, plan);

        var res = await c.PostAsJsonAsync("/api/v1/me/specialty-requests", new { planLineId = line, description = Desc, acknowledged = false });

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Json(res)).GetProperty("errors").TryGetProperty("acknowledged", out _).Should().BeTrue();
        (await Json(await c.GetAsync($"/api/v1/me/plans/{plan}/specialty-requests"))).GetProperty("requests").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Submit_WhenDescriptionTooShort_ShouldReturn400()
    {
        using var app = NewApp();
        var c = await Customer(app);
        var line = await AddLine(app, c, Guid.NewGuid());

        var res = await c.PostAsJsonAsync("/api/v1/me/specialty-requests", new { planLineId = line, description = "short", acknowledged = true });

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Json(res)).GetProperty("errors").TryGetProperty("description", out _).Should().BeTrue();
    }

    [Fact]
    public async Task Submit_WhenLineBelongsToAnotherCustomer_ShouldReturn404()
    {
        using var app = NewApp();
        var owner = await Customer(app);
        var line = await AddLine(app, owner, Guid.NewGuid());
        var other = await Customer(app);

        var res = await other.PostAsJsonAsync("/api/v1/me/specialty-requests", new { planLineId = line, description = Desc, acknowledged = true });

        res.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Endpoints_WhenNotSignedIn_ShouldReturn401()
    {
        using var app = NewApp();
        var c = app.CreateClient();

        (await c.PostAsJsonAsync("/api/v1/me/specialty-requests", new { planLineId = Guid.NewGuid(), description = Desc, acknowledged = true }))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await c.GetAsync($"/api/v1/me/plans/{Guid.NewGuid()}/specialty-requests")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task List_WhenAnotherCustomersPlan_ShouldShowNothing()
    {
        using var app = NewApp();
        var owner = await Customer(app);
        var plan = Guid.NewGuid();
        var line = await AddLine(app, owner, plan);
        await owner.PostAsJsonAsync("/api/v1/me/specialty-requests", new { planLineId = line, description = Desc, acknowledged = true });
        var other = await Customer(app);

        var j = await Json(await other.GetAsync($"/api/v1/me/plans/{plan}/specialty-requests"));

        j.GetProperty("requests").GetArrayLength().Should().Be(0);
        j.GetProperty("unconfirmed").GetArrayLength().Should().Be(0);
    }
}
