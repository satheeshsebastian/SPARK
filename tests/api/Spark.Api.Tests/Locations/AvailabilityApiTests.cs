using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Spark.Api.Tests.Health;
using Spark.Domain.Locations;
using Spark.Infrastructure.Persistence;

namespace Spark.Api.Tests.Locations;

public class AvailabilityApiTests
{
    private const string Password = "Correct-Horse-9";

    private static SparkApiFactory NewApp() => new("InMemory", "availability-" + Guid.NewGuid());

    private static async Task<JsonElement> Json(HttpResponseMessage r) => JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;

    private static void SeedLocation(SparkApiFactory app, string name, string zip, bool active = true, int capacity = 4)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
        var l = Location.Create(name, "America/Chicago", [zip], capacity);
        if (!active) l.Update(l.Name, l.TimeZone, l.PostalCodes, l.DefaultCapacity, false);
        db.Set<Location>().Add(l);
        db.SaveChanges();
    }

    private static async Task<HttpClient> Customer(SparkApiFactory f)
    {
        var c = f.CreateClient();
        var email = $"api-{Guid.NewGuid():N}@example.com";
        (await c.PostAsJsonAsync("/api/v1/auth/register", new { email, password = Password, name = "Jordan Rivera" })).StatusCode.Should().Be(HttpStatusCode.Accepted);
        var res = await c.PostAsJsonAsync("/api/v1/auth/signin", new { email, password = Password });
        var body = await Json(res);
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body.GetProperty("refreshToken").GetString());
        return c;
    }

    private static async Task<Guid> AddHome(HttpClient c, string zip)
    {
        var res = await c.PostAsJsonAsync("/api/v1/me/homes", new
        {
            nickname = "Home", street = "412 Maple St", city = "Plano", state = "TX", zip, country = "US", homeType = "single-family", sizeSqFt = 2400,
        });
        res.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await Json(res)).GetProperty("id").GetGuid();
    }

    // ---- AC-055 ----
    [Fact]
    public async Task GetAvailability_WhenZipInActiveArea_ShouldReturnServiceableLocationAndNextDate()
    {
        using var app = NewApp();
        SeedLocation(app, "Dallas-Fort Worth", "75074");

        var res = await app.CreateClient().GetAsync("/api/v1/availability?postalCode=75074");

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var j = await Json(res);
        j.GetProperty("serviceable").GetBoolean().Should().BeTrue();
        j.GetProperty("locationName").GetString().Should().Be("Dallas-Fort Worth");
        j.GetProperty("locationId").GetGuid().Should().NotBeEmpty();
        DateOnly.Parse(j.GetProperty("nextBookableDate").GetString()!).Should().BeAfter(DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1)).AddDays(-2));
        j.GetProperty("canCheckout").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task HomeAvailability_WhenHomeInServedZip_ShouldShowServingLocation()
    {
        using var app = NewApp();
        SeedLocation(app, "Dallas-Fort Worth", "75074");
        var c = await Customer(app);
        var home = await AddHome(c, "75074");

        var res = await c.GetAsync($"/api/v1/me/homes/{home}/availability");

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var j = await Json(res);
        j.GetProperty("homeId").GetGuid().Should().Be(home);
        j.GetProperty("availability").GetProperty("locationName").GetString().Should().Be("Dallas-Fort Worth");
        j.GetProperty("availability").GetProperty("nextBookableDate").GetString().Should().NotBeNullOrEmpty();
    }

    // ---- AC-056 ----
    [Theory]
    [InlineData("99501")]
    [InlineData("bad")]
    [InlineData("")]
    public async Task GetAvailability_WhenOutsideAreas_ShouldNotBeServiceable(string zip)
    {
        using var app = NewApp();
        SeedLocation(app, "Dallas-Fort Worth", "75074");

        var j = await Json(await app.CreateClient().GetAsync($"/api/v1/availability?postalCode={zip}"));

        j.GetProperty("serviceable").GetBoolean().Should().BeFalse();
        j.GetProperty("canCheckout").GetBoolean().Should().BeFalse();
        j.GetProperty("nextBookableDate").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task GetAvailability_WhenLocationDeactivated_ShouldNotBeServiceable()
    {
        using var app = NewApp();
        SeedLocation(app, "Dallas-Fort Worth", "75074", active: false);

        var j = await Json(await app.CreateClient().GetAsync("/api/v1/availability?postalCode=75074"));

        j.GetProperty("serviceable").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task HomeAvailability_WhenHomeOutsideAreas_ShouldBlockCheckout()
    {
        using var app = NewApp();
        SeedLocation(app, "Dallas-Fort Worth", "75074");
        var c = await Customer(app);
        var home = await AddHome(c, "99501");

        var j = await Json(await c.GetAsync($"/api/v1/me/homes/{home}/availability"));

        j.GetProperty("availability").GetProperty("serviceable").GetBoolean().Should().BeFalse();
        j.GetProperty("availability").GetProperty("canCheckout").GetBoolean().Should().BeFalse();
    }

    // ---- authorization ----
    [Fact]
    public async Task HomeAvailability_WhenNoOrBadCredential_ShouldReturn401()
    {
        using var app = NewApp();
        var path = $"/api/v1/me/homes/{Guid.NewGuid()}/availability";
        var c = app.CreateClient();
        (await c.GetAsync(path)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "not-a-session");
        (await c.GetAsync(path)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task HomeAvailability_WhenHomeBelongsToAnotherCustomer_ShouldReturn404()
    {
        using var app = NewApp();
        SeedLocation(app, "Dallas-Fort Worth", "75074");
        var owner = await Customer(app);
        var home = await AddHome(owner, "75074");
        var other = await Customer(app);

        (await other.GetAsync($"/api/v1/me/homes/{home}/availability")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await other.GetAsync($"/api/v1/me/homes/{Guid.NewGuid()}/availability")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
