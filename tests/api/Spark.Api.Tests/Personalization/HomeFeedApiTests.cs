using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Spark.Api.Tests.Health;
using Spark.Application.Identity;
using Spark.Domain.Authorization;
using Spark.Domain.Identity;
using Spark.Infrastructure.Persistence;

namespace Spark.Api.Tests.Personalization;

public class HomeFeedApiTests
{
    private const string Password = "Correct-Horse-9";
    private const string Feed = "/api/v1/me/home-feed";

    private static SparkApiFactory NewApp() => new("InMemory", "homefeed-" + Guid.NewGuid());

    private static async Task<JsonElement> Json(HttpResponseMessage r) => JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;

    private sealed record Customer(HttpClient Client, Guid Id);

    private static async Task<Customer> NewCustomer(SparkApiFactory f)
    {
        var c = f.CreateClient();
        var email = $"api-{Guid.NewGuid():N}@example.com";
        (await c.PostAsJsonAsync("/api/v1/auth/register", new { email, password = Password, name = "Jordan Rivera" })).StatusCode.Should().Be(HttpStatusCode.Accepted);
        var res = await c.PostAsJsonAsync("/api/v1/auth/signin", new { email, password = Password });
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await Json(res)).GetProperty("refreshToken").GetString());
        using var scope = f.Services.CreateScope();
        var id = await scope.ServiceProvider.GetRequiredService<SparkDbContext>().Set<Account>().Where(a => a.Email == email).Select(a => a.Id).SingleAsync();
        return new Customer(c, id);
    }

    private static async Task<HttpClient> Central(SparkApiFactory app)
    {
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
            db.Set<StaffUser>().Add(StaffUser.Create("central@spark.example", "Test Staff", hasher.Hash(Password), StaffRole.CentralAdmin, []));
            db.SaveChanges();
        }
        var c = app.CreateClient();
        var res = await c.PostAsJsonAsync("/api/v1/staff/auth/signin", new { email = "central@spark.example", password = Password });
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await Json(res)).GetProperty("accessToken").GetString());
        return c;
    }

    private static async Task<Guid> PostId(HttpClient c, string url, object body)
    {
        var res = await c.PostAsJsonAsync(url, body);
        res.StatusCode.Should().Be(HttpStatusCode.Created, await res.Content.ReadAsStringAsync());
        return (await Json(res)).GetProperty("id").GetGuid();
    }

    private static async Task<Guid> Window(HttpClient c, string collection)
    {
        var today = DateTime.UtcNow.Date;
        return await PostId(c, "/api/v1/admin/seasons", new
        {
            collection, year = today.Year, bookingOpens = today.AddDays(-5).ToString("yyyy-MM-dd"), bookingCloses = today.AddDays(30).ToString("yyyy-MM-dd"),
            serviceStart = today.AddDays(31).ToString("yyyy-MM-dd"), serviceEnd = today.AddDays(60).ToString("yyyy-MM-dd"),
        });
    }

    /// <summary>Seeds two published packages (Cottage Blossom in Spring, Rustic Harvest in Fall) and one draft.</summary>
    private static async Task SeedPackages(HttpClient c)
    {
        var item = await PostId(c, "/api/v1/admin/items", new { sku = "WREATH-1", name = "Wreath", category = "Door", unit = "each" });
        var room = await PostId(c, "/api/v1/admin/room-types", new { name = "Living room" });
        var area = await PostId(c, "/api/v1/admin/exterior-areas", new { name = "Porch" });
        var tiers = (await Json(await c.GetAsync("/api/v1/admin/tiers"))).GetProperty("tiers").EnumerateArray().Select(t => t.GetProperty("id").GetGuid()).ToArray();
        var spring = await Window(c, "Spring");
        var fall = await Window(c, "Fall");
        await Package(c, item, room, area, tiers, spring, "Cottage Blossom", "Spring", true);
        await Package(c, item, room, area, tiers, fall, "Rustic Harvest", "Fall", true);
        await Package(c, item, room, area, tiers, fall, "Draft Fall", "Fall", false);
    }

    private static async Task Package(HttpClient c, Guid item, Guid room, Guid area, Guid[] tiers, Guid window, string name, string collection, bool publish)
    {
        var id = await PostId(c, "/api/v1/admin/packages", new
        {
            name, collection, defaultRooms = 3, maxRooms = 8, seasonWindowId = window, description = "Warm tones",
            imageUrl = "https://cdn.example.com/p.jpg", imageAlt = "Porch with wreath",
        });
        var interior = new { scopes = new[] { new { roomTypeId = (Guid?)room, areaId = (Guid?)null, optional = false, optionalPrice = (long?)null,
            items = new[] { new { catalogItemId = item, perTier = tiers.Select((t, i) => new { tierId = t, quantity = i + 1, qualityNote = "Interior " + i }).ToArray() } } } } };
        var exterior = new { scopes = new[] { new { roomTypeId = (Guid?)null, areaId = (Guid?)area, optional = false, optionalPrice = (long?)null,
            items = new[] { new { catalogItemId = item, perTier = tiers.Select((t, i) => new { tierId = t, quantity = i + 2, qualityNote = (string?)null }).ToArray() } } } } };
        var prices = tiers.SelectMany((t, i) => new object[]
        {
            new { part = "INTERIOR", tierId = t, basePrice = 39000 + i * 1000, extraRoomPrice = (long?)9500 },
            new { part = "EXTERIOR", tierId = t, basePrice = 29000 + i * 1000, extraRoomPrice = (long?)null },
        }).ToArray();
        (await c.PutAsJsonAsync($"/api/v1/admin/packages/{id}/parts/INTERIOR", interior)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.PutAsJsonAsync($"/api/v1/admin/packages/{id}/parts/EXTERIOR", exterior)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.PutAsJsonAsync($"/api/v1/admin/packages/{id}/prices", prices)).StatusCode.Should().Be(HttpStatusCode.OK);
        if (publish) (await c.PostAsync($"/api/v1/admin/packages/{id}/publish", null)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private static async Task Interests(Customer c, params string[] styles) =>
        (await c.Client.PutAsJsonAsync("/api/v1/me/preferences", new { roomTypes = Array.Empty<string>(), styles, colors = Array.Empty<string>() }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

    private static string[] Names(JsonElement body) => body.GetProperty("packages").EnumerateArray().Select(p => p.GetProperty("name").GetString()!).ToArray();

    [Fact]
    public async Task Get_WhenNotSignedIn_ShouldReturn401()
    {
        using var app = NewApp();

        var res = await app.CreateClient().GetAsync(Feed);

        res.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await Json(res)).GetProperty("code").GetString().Should().Be("UNAUTHENTICATED");
    }

    // AC-104
    [Fact]
    public async Task Get_WhenInterestsStated_ShouldReturnMatchingPackagesOffersAndBalance()
    {
        using var app = NewApp();
        var admin = await Central(app);
        await SeedPackages(admin);
        var c = await NewCustomer(app);
        await Interests(c, "Cottage");
        (await admin.PostAsJsonAsync("/api/v1/admin/loyalty/earn", new
        {
            accountId = c.Id, orderRef = "SP-1", lineRef = "L1", tierCode = "PREMIUM", eligibleMinor = 64000,
        })).StatusCode.Should().Be(HttpStatusCode.Created);

        var res = await c.Client.GetAsync(Feed);

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await Json(res);
        Names(body).Should().Equal("Cottage Blossom");
        body.GetProperty("newUser").GetBoolean().Should().BeFalse();
        body.GetProperty("firstName").GetString().Should().Be("Jordan");
        body.GetProperty("scope").GetString().Should().Be("MATCHED");
        body.GetProperty("interests").GetProperty("styles").EnumerateArray().Select(s => s.GetString()).Should().Equal("Cottage");
        body.GetProperty("points").GetProperty("balance").GetInt32().Should().Be(1280);
        body.GetProperty("offers").GetArrayLength().Should().BeGreaterThan(0);
    }

    // AC-105
    [Fact]
    public async Task Get_WhenScopeAll_ShouldReturnEveryPublishedPackageRegardlessOfInterests()
    {
        using var app = NewApp();
        var admin = await Central(app);
        await SeedPackages(admin);
        var c = await NewCustomer(app);
        await Interests(c, "Cottage");

        var res = await c.Client.GetAsync(Feed + "?scope=all");

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await Json(res);
        Names(body).Should().BeEquivalentTo("Cottage Blossom", "Rustic Harvest");
        body.GetProperty("scope").GetString().Should().Be("ALL");
    }

    [Fact]
    public async Task Get_WhenFirstVisitWithoutInterests_ShouldBeNewUserThenReturning()
    {
        using var app = NewApp();
        var c = await NewCustomer(app);

        var first = await Json(await c.Client.GetAsync(Feed));
        var second = await Json(await c.Client.GetAsync(Feed));

        first.GetProperty("newUser").GetBoolean().Should().BeTrue();
        first.GetProperty("points").GetProperty("balance").GetInt32().Should().Be(0);
        first.GetProperty("offers").GetArrayLength().Should().Be(0);
        second.GetProperty("newUser").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Get_WhenScopeInvalid_ShouldReturn400()
    {
        using var app = NewApp();
        var c = await NewCustomer(app);

        var res = await c.Client.GetAsync(Feed + "?scope=bogus");

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Json(res)).GetProperty("code").GetString().Should().Be("VALIDATION_FAILED");
    }
}
