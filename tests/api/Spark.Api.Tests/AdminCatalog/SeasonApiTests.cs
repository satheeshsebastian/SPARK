using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Spark.Api.Tests.Health;
using Spark.Application.Identity;
using Spark.Domain.Authorization;
using Spark.Infrastructure.Persistence;

namespace Spark.Api.Tests.AdminCatalog;

public class SeasonApiTests
{
    private const string Password = "Correct-Horse-9";

    private static SparkApiFactory NewApp() => new("InMemory", "seasons-" + Guid.NewGuid());

    private static void Seed(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> app, StaffRole role, string email, params Guid[] locations)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
        db.Set<StaffUser>().Add(StaffUser.Create(email, "Test Staff", hasher.Hash(Password), role, locations));
        db.SaveChanges();
    }

    private static async Task<HttpClient> SignedIn(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> app, string email)
    {
        var c = app.CreateClient();
        var res = await c.PostAsJsonAsync("/api/v1/staff/auth/signin", new { email, password = Password });
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var token = JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement.GetProperty("accessToken").GetString();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return c;
    }

    private static async Task<HttpClient> Central(SparkApiFactory app)
    {
        Seed(app, StaffRole.CentralAdmin, "central@spark.example");
        return await SignedIn(app, "central@spark.example");
    }

    private static async Task<JsonElement> Json(HttpResponseMessage r) => JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;

    private static object Body(string collection = "Summer", int year = 2027, string opens = "2027-03-01", string closes = "2027-06-01") => new
    {
        collection, year, bookingOpens = opens, bookingCloses = closes, serviceStart = "2027-06-01", serviceEnd = "2027-08-31",
    };

    private static async Task<Guid> Create(HttpClient c, object? body = null)
    {
        var res = await c.PostAsJsonAsync("/api/v1/admin/seasons", body ?? Body());
        res.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await Json(res)).GetProperty("id").GetGuid();
    }

    // ---- AC-027 -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task PostAndPut_WhenCentralAdmin_ShouldSaveWindowsAndList()
    {
        using var app = NewApp();
        var c = await Central(app);

        var id = await Create(c);
        var put = await c.PutAsJsonAsync($"/api/v1/admin/seasons/{id}", Body(opens: "2027-04-01"));

        put.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Json(put)).GetProperty("bookingOpens").GetString().Should().Be("2027-04-01");
        var list = (await Json(await c.GetAsync("/api/v1/admin/seasons"))).GetProperty("seasons");
        list.GetArrayLength().Should().Be(1);
        list[0].GetProperty("bookingOpens").GetString().Should().Be("2027-04-01");
        list[0].GetProperty("serviceEnd").GetString().Should().Be("2027-08-31");
    }

    [Fact]
    public async Task Storefront_ShouldReflectSavedWindowsWithoutSignIn()
    {
        using var app = NewApp();
        var c = await Central(app);
        var today = DateTime.UtcNow.Date;
        string Day(int offset) => today.AddDays(offset).ToString("yyyy-MM-dd");
        await Create(c, Body("Summer", today.Year, Day(-10), Day(10)));
        await Create(c, Body("Fall", today.Year, Day(5), Day(30)));
        await Create(c, Body("Spring", today.Year, Day(-60), Day(-30)));

        var res = await app.CreateClient().GetAsync("/api/v1/seasons");

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var seasons = (await Json(res)).GetProperty("seasons").EnumerateArray().ToDictionary(s => s.GetProperty("collection").GetString()!);
        seasons["Summer"].GetProperty("availability").GetString().Should().Be("open");
        seasons["Summer"].GetProperty("selectable").GetBoolean().Should().BeTrue();
        seasons["Fall"].GetProperty("availability").GetString().Should().Be("upcoming");
        seasons["Fall"].GetProperty("selectable").GetBoolean().Should().BeFalse();
        seasons["Spring"].GetProperty("availability").GetString().Should().Be("closed");
    }

    [Fact]
    public async Task Storefront_WhenWindowEdited_ShouldChange()
    {
        using var app = NewApp();
        var c = await Central(app);
        var today = DateTime.UtcNow.Date;
        var id = await Create(c, Body("Summer", today.Year, today.AddDays(5).ToString("yyyy-MM-dd"), today.AddDays(20).ToString("yyyy-MM-dd")));
        var anon = app.CreateClient();
        (await Json(await anon.GetAsync("/api/v1/seasons"))).GetProperty("seasons")[0].GetProperty("selectable").GetBoolean().Should().BeFalse();

        await c.PutAsJsonAsync($"/api/v1/admin/seasons/{id}",
            Body("Summer", today.Year, today.AddDays(-1).ToString("yyyy-MM-dd"), today.AddDays(20).ToString("yyyy-MM-dd")));

        (await Json(await anon.GetAsync("/api/v1/seasons"))).GetProperty("seasons")[0].GetProperty("selectable").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task Post_WhenClosesBeforeOpensOrNullBody_ShouldReturn400WithFieldErrors()
    {
        using var app = NewApp();
        var c = await Central(app);

        var bad = await c.PostAsJsonAsync("/api/v1/admin/seasons", Body(opens: "2027-06-01", closes: "2027-03-01"));
        var empty = await c.PostAsync("/api/v1/admin/seasons", new StringContent("null", System.Text.Encoding.UTF8, "application/json"));

        bad.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Json(bad)).GetProperty("errors").GetProperty("bookingCloses").GetString().Should().Be("Booking closes must be after it opens.");
        empty.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Json(await c.GetAsync("/api/v1/admin/seasons"))).GetProperty("seasons").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Post_WhenDuplicateCollectionYear_ShouldReturn409()
    {
        using var app = NewApp();
        var c = await Central(app);
        await Create(c);

        var res = await c.PostAsJsonAsync("/api/v1/admin/seasons", Body());

        res.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await Json(res)).GetProperty("code").GetString().Should().Be("SEASON_EXISTS");
    }

    [Fact]
    public async Task Put_WhenUnknownId_ShouldReturn404()
    {
        using var app = NewApp();
        var c = await Central(app);

        (await c.PutAsJsonAsync($"/api/v1/admin/seasons/{Guid.NewGuid()}", Body())).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ---- authorization ------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("GET")]
    [InlineData("POST")]
    public async Task AdminSeasons_WhenNoToken_ShouldReturn401(string method)
    {
        using var app = NewApp();
        var res = await app.CreateClient().SendAsync(new HttpRequestMessage(new HttpMethod(method), "/api/v1/admin/seasons"));
        res.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task AdminSeasons_WhenCustomerToken_ShouldReturn403()
    {
        using var app = NewApp();
        var c = app.CreateClient();
        var email = $"cust-{Guid.NewGuid():N}@example.com";
        await c.PostAsJsonAsync("/api/v1/auth/register", new { email, password = Password, name = "Jordan" });
        var s = await c.PostAsJsonAsync("/api/v1/auth/signin", new { email, password = Password });
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await Json(s)).GetProperty("accessToken").GetString());

        (await c.GetAsync("/api/v1/admin/seasons")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData(StaffRole.LocationAdmin)]
    [InlineData(StaffRole.LocationCrewManager)]
    public async Task AdminSeasons_WhenLocationStaff_ShouldReturn403ForReadAndWrite(StaffRole role)
    {
        using var app = NewApp();
        var central = await Central(app);
        var id = await Create(central);
        Seed(app, role, "loc@spark.example", Guid.NewGuid());
        var c = await SignedIn(app, "loc@spark.example");

        (await c.GetAsync("/api/v1/admin/seasons")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await c.PostAsJsonAsync("/api/v1/admin/seasons", Body("Fall"))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await c.PutAsJsonAsync($"/api/v1/admin/seasons/{id}", Body(opens: "2027-05-01"))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Json(await central.GetAsync("/api/v1/admin/seasons"))).GetProperty("seasons")[0].GetProperty("bookingOpens").GetString().Should().Be("2027-03-01");
    }
}
