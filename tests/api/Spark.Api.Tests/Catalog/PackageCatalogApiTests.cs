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

namespace Spark.Api.Tests.Catalog;

public class PackageCatalogApiTests
{
    private const string Password = "Correct-Horse-9";

    private static SparkApiFactory NewApp() => new("InMemory", "pkgcatalog-" + Guid.NewGuid());

    private static async Task<JsonElement> Json(HttpResponseMessage r) => JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;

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

    private sealed record Seed(Guid Item, Guid Room, Guid Area, Guid[] Tiers);

    private static async Task<Seed> SeedCatalog(HttpClient c)
    {
        var item = await PostId(c, "/api/v1/admin/items", new { sku = "WREATH-1", name = "Wreath", category = "Door", unit = "each" });
        var room = await PostId(c, "/api/v1/admin/room-types", new { name = "Living room" });
        var area = await PostId(c, "/api/v1/admin/exterior-areas", new { name = "Porch" });
        var tiers = (await Json(await c.GetAsync("/api/v1/admin/tiers"))).GetProperty("tiers").EnumerateArray().Select(t => t.GetProperty("id").GetGuid()).ToArray();
        return new Seed(item, room, area, tiers);
    }

    private static Task<Guid> Window(HttpClient c, string collection, int openOffsetDays, int closeOffsetDays)
    {
        var today = DateTime.UtcNow.Date;
        return PostId(c, "/api/v1/admin/seasons", new
        {
            collection, year = today.Year, bookingOpens = today.AddDays(openOffsetDays).ToString("yyyy-MM-dd"),
            bookingCloses = today.AddDays(closeOffsetDays).ToString("yyyy-MM-dd"),
            serviceStart = today.AddDays(closeOffsetDays + 1).ToString("yyyy-MM-dd"), serviceEnd = today.AddDays(closeOffsetDays + 30).ToString("yyyy-MM-dd"),
        });
    }

    /// <summary>Creates a complete package; publishes it when asked.</summary>
    private static async Task<Guid> Package(HttpClient c, Seed k, Guid window, string name, string collection, bool publish = true)
    {
        var id = await PostId(c, "/api/v1/admin/packages", new
        {
            name, collection, defaultRooms = 3, maxRooms = 8, seasonWindowId = window, description = "Warm harvest tones",
            imageUrl = "https://cdn.example.com/p.jpg", imageAlt = "Porch with wreath",
        });
        var interior = new { scopes = new[] { new { roomTypeId = (Guid?)k.Room, areaId = (Guid?)null, optional = false, optionalPrice = (long?)null,
            items = new[] { new { catalogItemId = k.Item, perTier = k.Tiers.Select((t, i) => new { tierId = t, quantity = i + 1, qualityNote = "Interior " + i }).ToArray() } } } } };
        var exterior = new { scopes = new[] { new { roomTypeId = (Guid?)null, areaId = (Guid?)k.Area, optional = false, optionalPrice = (long?)null,
            items = new[] { new { catalogItemId = k.Item, perTier = k.Tiers.Select((t, i) => new { tierId = t, quantity = i + 2, qualityNote = (string?)null }).ToArray() } } } } };
        var prices = k.Tiers.SelectMany((t, i) => new object[]
        {
            new { part = "INTERIOR", tierId = t, basePrice = 39000 + i * 1000, extraRoomPrice = (long?)9500 },
            new { part = "EXTERIOR", tierId = t, basePrice = 29000 + i * 1000, extraRoomPrice = (long?)null },
        }).ToArray();
        (await c.PutAsJsonAsync($"/api/v1/admin/packages/{id}/parts/INTERIOR", interior)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.PutAsJsonAsync($"/api/v1/admin/packages/{id}/parts/EXTERIOR", exterior)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.PutAsJsonAsync($"/api/v1/admin/packages/{id}/prices", prices)).StatusCode.Should().Be(HttpStatusCode.OK);
        if (publish) (await c.PostAsync($"/api/v1/admin/packages/{id}/publish", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        return id;
    }

    [Fact]
    public async Task List_WhenAnonymous_ShouldExposeOnlyPublishedPackagesInOpenWindow()
    {
        using var app = NewApp();
        var admin = await Central(app);
        var k = await SeedCatalog(admin);
        var open = await Window(admin, "Fall", -5, 30);
        var closed = await Window(admin, "Spring", -90, -10);
        var published = await Package(admin, k, open, "Fall Cozy Home", "Fall");
        await Package(admin, k, open, "Draft Fall", "Fall", publish: false);
        await Package(admin, k, closed, "Closed Spring", "Spring");
        var retired = await Package(admin, k, open, "Retired Fall", "Fall");
        (await admin.PostAsync($"/api/v1/admin/packages/{retired}/retire", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        var res = await app.CreateClient().GetAsync("/api/v1/catalog/packages");

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await Json(res);
        body.GetProperty("count").GetInt32().Should().Be(1);
        var p = body.GetProperty("packages")[0];
        p.GetProperty("id").GetGuid().Should().Be(published);
        p.GetProperty("name").GetString().Should().Be("Fall Cozy Home");
        p.GetProperty("altText").GetString().Should().Be("Porch with wreath");
        p.GetProperty("fromPrice").GetProperty("interior").GetInt64().Should().Be(39000);
        p.GetProperty("fromPrice").GetProperty("exterior").GetInt64().Should().Be(29000);
        p.GetProperty("tiers").EnumerateArray().Select(t => t.GetString()).Should().Equal("Essential", "Signature", "Premium");
    }

    [Fact]
    public async Task List_WhenFiltered_ShouldReturnMatchingPackagesWithCount()
    {
        using var app = NewApp();
        var admin = await Central(app);
        var k = await SeedCatalog(admin);
        var fall = await Window(admin, "Fall", -5, 30);
        var summer = await Window(admin, "Summer", -5, 30);
        await Package(admin, k, fall, "Fall Cozy Home", "Fall");
        await Package(admin, k, summer, "Summer Coastal Patio", "Summer");
        var anon = app.CreateClient();

        var bySeason = await Json(await anon.GetAsync("/api/v1/catalog/packages?season=Summer"));
        var byRoom = await Json(await anon.GetAsync("/api/v1/catalog/packages?roomType=Living%20room&exteriorArea=porch&scope=BOTH"));
        var none = await Json(await anon.GetAsync("/api/v1/catalog/packages?style=gothic"));

        bySeason.GetProperty("count").GetInt32().Should().Be(1);
        bySeason.GetProperty("packages")[0].GetProperty("name").GetString().Should().Be("Summer Coastal Patio");
        byRoom.GetProperty("count").GetInt32().Should().Be(2);
        none.GetProperty("count").GetInt32().Should().Be(0);
    }

    [Theory]
    [InlineData("scope=ROOF")]
    public async Task List_WhenScopeInvalid_ShouldReturn400(string query)
    {
        using var app = NewApp();

        var res = await app.CreateClient().GetAsync("/api/v1/catalog/packages?" + query);

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Json(res)).GetProperty("code").GetString().Should().Be("VALIDATION_FAILED");
    }

    [Fact]
    public async Task List_WhenFilterTooLong_ShouldReturn400()
    {
        using var app = NewApp();

        var res = await app.CreateClient().GetAsync("/api/v1/catalog/packages?style=" + new string('a', 101));

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Detail_WhenPublishedAndOpen_ShouldReturnPartsItemsPerTierPricesAndAlt()
    {
        using var app = NewApp();
        var admin = await Central(app);
        var k = await SeedCatalog(admin);
        var id = await Package(admin, k, await Window(admin, "Fall", -5, 30), "Fall Cozy Home", "Fall");

        var res = await app.CreateClient().GetAsync($"/api/v1/catalog/packages/{id}");

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var d = await Json(res);
        d.GetProperty("defaultRooms").GetInt32().Should().Be(3);
        d.GetProperty("maxRooms").GetInt32().Should().Be(8);
        d.GetProperty("altText").GetString().Should().Be("Porch with wreath");
        d.GetProperty("tiers").GetArrayLength().Should().Be(3);
        var parts = d.GetProperty("parts");
        parts.GetArrayLength().Should().Be(2);
        parts[0].GetProperty("kind").GetString().Should().Be("INTERIOR");
        var perTier = parts[0].GetProperty("scopes")[0].GetProperty("items")[0].GetProperty("perTier");
        perTier.EnumerateArray().Select(t => t.GetProperty("quantity").GetInt32()).Should().Equal(1, 2, 3);
        parts[0].GetProperty("prices")[0].GetProperty("extraRoomPrice").GetInt64().Should().Be(9500);
        parts[1].GetProperty("prices")[0].GetProperty("extraRoomPrice").ValueKind.Should().Be(JsonValueKind.Null);
        d.GetProperty("restrictions").GetArrayLength().Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task Detail_WhenDraftRetiredClosedOrUnknown_ShouldReturn404PackageNotAvailable()
    {
        using var app = NewApp();
        var admin = await Central(app);
        var k = await SeedCatalog(admin);
        var open = await Window(admin, "Fall", -5, 30);
        var closed = await Window(admin, "Spring", -90, -10);
        var draft = await Package(admin, k, open, "Draft", "Fall", publish: false);
        var retired = await Package(admin, k, open, "Retired", "Fall");
        (await admin.PostAsync($"/api/v1/admin/packages/{retired}/retire", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        var outOfWindow = await Package(admin, k, closed, "Closed", "Spring");
        var anon = app.CreateClient();

        foreach (var id in new[] { draft, retired, outOfWindow, Guid.NewGuid() })
        {
            var res = await anon.GetAsync($"/api/v1/catalog/packages/{id}");
            res.StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await Json(res)).GetProperty("code").GetString().Should().Be("PACKAGE_NOT_AVAILABLE");
        }
    }
}
