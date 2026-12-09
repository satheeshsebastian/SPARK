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

namespace Spark.Api.Tests.Locations;

public class LocationApiTests
{
    private const string Password = "Correct-Horse-9";

    private static SparkApiFactory NewApp() => new("InMemory", "locations-" + Guid.NewGuid());

    private static void Seed(SparkApiFactory app, StaffRole role, string email, params Guid[] locations)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
        db.Set<StaffUser>().Add(StaffUser.Create(email, "Test Staff", hasher.Hash(Password), role, locations));
        db.SaveChanges();
    }

    private static async Task<HttpClient> SignedIn(SparkApiFactory app, string email)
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

    private static async Task<Guid> Create(HttpClient c, string name, string zips, string tz = "America/Chicago", int cap = 4)
    {
        var res = await c.PostAsJsonAsync("/api/v1/admin/locations", new { name, timeZone = tz, postalCodes = zips.Split(','), defaultCapacity = cap });
        res.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await Json(res)).GetProperty("id").GetGuid();
    }

    // ---- AC-011 -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Post_WhenCentralAdmin_ShouldSaveLocationAndUseZipsForAvailability()
    {
        using var app = NewApp();
        var c = await Central(app);

        var id = await Create(c, "Austin", "78701,78702");

        var list = await Json(await c.GetAsync("/api/v1/admin/locations"));
        list.GetProperty("items").EnumerateArray().Should().ContainSingle(x => x.GetProperty("id").GetGuid() == id);
        var area = await Json(await app.CreateClient().GetAsync("/api/v1/locations/service-area?postalCode=78702"));
        area.GetProperty("serviceable").GetBoolean().Should().BeTrue();
        area.GetProperty("locationId").GetGuid().Should().Be(id);
    }

    [Fact]
    public async Task Post_WhenZipOwnedByAnotherActiveLocation_ShouldReturn422AreaOverlap()
    {
        using var app = NewApp();
        var c = await Central(app);
        await Create(c, "Dallas-Fort Worth", "75074,75201");

        var res = await c.PostAsJsonAsync("/api/v1/admin/locations",
            new { name = "Plano", timeZone = "America/Chicago", postalCodes = new[] { "75074", "78701" }, defaultCapacity = 2 });

        res.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        var body = await Json(res);
        body.GetProperty("code").GetString().Should().Be("AREA_OVERLAP");
        body.GetProperty("postalCode").GetString().Should().Be("75074");
        (await Json(await c.GetAsync("/api/v1/admin/locations"))).GetProperty("items").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task Post_WhenInvalid_ShouldReturn400WithFieldErrors_AndNullBodyIsHandled()
    {
        using var app = NewApp();
        var c = await Central(app);

        var res = await c.PostAsJsonAsync("/api/v1/admin/locations", new { name = "", timeZone = "x", postalCodes = new[] { "12" }, defaultCapacity = -2 });

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var errors = (await Json(res)).GetProperty("errors");
        errors.TryGetProperty("name", out _).Should().BeTrue();
        errors.TryGetProperty("postalCodes", out _).Should().BeTrue();
        (await c.PostAsync("/api/v1/admin/locations", JsonContent.Create<object?>(null))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Put_WhenUnknownId_ShouldReturn404()
    {
        using var app = NewApp();
        var c = await Central(app);

        var res = await c.PutAsJsonAsync($"/api/v1/admin/locations/{Guid.NewGuid()}",
            new { name = "X", timeZone = "America/Chicago", postalCodes = new[] { "75074" }, defaultCapacity = 1 });

        res.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ---- AC-013 -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Put_WhenDeactivated_ShouldStopServiceability_AndOverlapAppliesToReactivation()
    {
        using var app = NewApp();
        var c = await Central(app);
        var id = await Create(c, "Columbus", "43215,43201", "America/New_York");
        var anon = app.CreateClient();

        var off = await c.PutAsJsonAsync($"/api/v1/admin/locations/{id}",
            new { name = "Columbus", timeZone = "America/New_York", postalCodes = new[] { "43215", "43201" }, defaultCapacity = 3, active = false });

        off.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Json(off)).GetProperty("active").GetBoolean().Should().BeFalse();
        (await Json(await anon.GetAsync("/api/v1/locations/service-area?postalCode=43215"))).GetProperty("serviceable").GetBoolean().Should().BeFalse();

        await Create(c, "Columbus North", "43215");
        var on = await c.PutAsJsonAsync($"/api/v1/admin/locations/{id}",
            new { name = "Columbus", timeZone = "America/New_York", postalCodes = new[] { "43215" }, defaultCapacity = 3, active = true });
        on.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    // ---- AC-012 / authorization ---------------------------------------------------------------------------------

    [Theory]
    [InlineData("GET")]
    [InlineData("POST")]
    public async Task AdminLocations_WhenNoToken_ShouldReturn401(string method)
    {
        using var app = NewApp();
        var res = await app.CreateClient().SendAsync(new HttpRequestMessage(new HttpMethod(method), "/api/v1/admin/locations"));
        res.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task AdminLocations_WhenCustomerToken_ShouldReturn403WithNoData()
    {
        using var app = NewApp();
        var central = await Central(app);
        await Create(central, "Austin", "78701");
        var c = app.CreateClient();
        var email = $"cust-{Guid.NewGuid():N}@example.com";
        await c.PostAsJsonAsync("/api/v1/auth/register", new { email, password = Password, name = "Jordan" });
        var s = await c.PostAsJsonAsync("/api/v1/auth/signin", new { email, password = Password });
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await Json(s)).GetProperty("accessToken").GetString());

        var res = await c.GetAsync("/api/v1/admin/locations");

        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await res.Content.ReadAsStringAsync()).Should().NotContain("Austin");
    }

    [Theory]
    [InlineData(StaffRole.LocationAdmin)]
    [InlineData(StaffRole.LocationCrewManager)]
    public async Task AdminLocations_WhenLocationStaff_ShouldReturn403ForReadAndWrite(StaffRole role)
    {
        using var app = NewApp();
        var central = await Central(app);
        var a = await Create(central, "Austin", "78701");
        Seed(app, role, "loc@spark.example", a);
        var c = await SignedIn(app, "loc@spark.example");

        var get = await c.GetAsync("/api/v1/admin/locations");
        var post = await c.PostAsJsonAsync("/api/v1/admin/locations",
            new { name = "Hack", timeZone = "America/Chicago", postalCodes = new[] { "11111" }, defaultCapacity = 1 });
        var put = await c.PutAsJsonAsync($"/api/v1/admin/locations/{a}",
            new { name = "Hack", timeZone = "America/Chicago", postalCodes = new[] { "78701" }, defaultCapacity = 1, active = false });

        get.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        post.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        put.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Json(await central.GetAsync("/api/v1/admin/locations"))).GetProperty("items").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task StaffLocations_WhenLocationAdminOfA_ShouldNotSeeLocationB_ButCentralSeesAll()
    {
        using var app = NewApp();
        var central = await Central(app);
        var a = await Create(central, "Austin", "78701");
        var b = await Create(central, "Atlanta", "30060", "America/New_York");
        Seed(app, StaffRole.LocationAdmin, "a@spark.example", a);
        var c = await SignedIn(app, "a@spark.example");

        var list = await Json(await c.GetAsync("/api/v1/staff/locations"));
        list.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("id").GetGuid()).Should().Equal(a);

        (await c.GetAsync($"/api/v1/staff/locations/{a}")).StatusCode.Should().Be(HttpStatusCode.OK);
        var other = await c.GetAsync($"/api/v1/staff/locations/{b}");
        other.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await other.Content.ReadAsStringAsync()).Should().NotContain("Atlanta").And.NotContain("30060");

        (await Json(await central.GetAsync("/api/v1/staff/locations"))).GetProperty("items").GetArrayLength().Should().Be(2);
        (await central.GetAsync($"/api/v1/staff/locations/{b}")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await central.GetAsync($"/api/v1/staff/locations/{Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task StaffLocations_WhenListedWithLocationIdQueryOfOtherLocation_ShouldReturn403()
    {
        using var app = NewApp();
        var central = await Central(app);
        var a = await Create(central, "Austin", "78701");
        var b = await Create(central, "Atlanta", "30060", "America/New_York");
        Seed(app, StaffRole.LocationCrewManager, "crew@spark.example", a);
        var c = await SignedIn(app, "crew@spark.example");

        (await c.GetAsync($"/api/v1/staff/locations?locationId={b}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await c.GetAsync("/api/v1/staff/locations")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ServiceArea_WhenAnonymousAndInvalidZip_ShouldReturnNotServiceable()
    {
        using var app = NewApp();
        var res = await Json(await app.CreateClient().GetAsync("/api/v1/locations/service-area?postalCode=abc"));
        res.GetProperty("serviceable").GetBoolean().Should().BeFalse();
        res.GetProperty("locationId").ValueKind.Should().Be(JsonValueKind.Null);
    }
}
