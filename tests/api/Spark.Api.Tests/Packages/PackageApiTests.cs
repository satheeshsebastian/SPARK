using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Spark.Api.Tests.Health;
using Spark.Application.Admin.Packages;
using Spark.Application.Catalog;
using Spark.Application.Identity;
using Spark.Application.Packages;
using Spark.Domain.Authorization;
using Spark.Domain.Packages;
using Spark.Infrastructure.Persistence;

namespace Spark.Api.Tests.Packages;

public class PackageApiTests
{
    private const string Password = "Correct-Horse-9";

    private static SparkApiFactory NewApp() => new("InMemory", "packages-" + Guid.NewGuid());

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

    private sealed record Catalog(Guid Item, Guid Room, Guid Area, Guid Season, Guid[] Tiers);

    private static async Task<Guid> PostId(HttpClient c, string url, object body)
    {
        var res = await c.PostAsJsonAsync(url, body);
        res.StatusCode.Should().Be(HttpStatusCode.Created, await res.Content.ReadAsStringAsync());
        return (await Json(res)).GetProperty("id").GetGuid();
    }

    private static async Task<Catalog> SeedCatalog(HttpClient c)
    {
        var item = await PostId(c, "/api/v1/admin/items", new { sku = "WREATH-1", name = "Wreath", category = "Door", unit = "each" });
        var room = await PostId(c, "/api/v1/admin/room-types", new { name = "Living room" });
        var area = await PostId(c, "/api/v1/admin/exterior-areas", new { name = "Porch" });
        var season = await PostId(c, "/api/v1/admin/seasons", new
        {
            collection = "Fall", year = 2026, bookingOpens = "2026-08-01", bookingCloses = "2026-11-01", serviceStart = "2026-09-01", serviceEnd = "2026-11-15",
        });
        var tiers = (await Json(await c.GetAsync("/api/v1/admin/tiers"))).GetProperty("tiers").EnumerateArray().Select(t => t.GetProperty("id").GetGuid()).ToArray();
        return new Catalog(item, room, area, season, tiers);
    }

    private static object PackageBody(Catalog k, string name = "Fall Cozy Home", string collection = "Fall", int rooms = 3, int max = 8, string? alt = "Autumn porch") =>
        new { name, collection, defaultRooms = rooms, maxRooms = max, seasonWindowId = k.Season, description = "Cozy", imageUrl = "https://cdn.example.com/fall.jpg", imageAlt = alt };

    private static object InteriorBody(Catalog k, int[]? tierIdx = null) => new
    {
        scopes = new[]
        {
            new
            {
                roomTypeId = (Guid?)k.Room, areaId = (Guid?)null, optional = false, optionalPrice = (long?)null,
                items = new[] { new { catalogItemId = k.Item, perTier = (tierIdx ?? [0, 1, 2]).Select(i => new { tierId = k.Tiers[i], quantity = i + 1, qualityNote = "Fresh " + i }).ToArray() } },
            },
        },
    };

    private static object ExteriorBody(Catalog k, bool optional = false) => new
    {
        scopes = new[]
        {
            new
            {
                roomTypeId = (Guid?)null, areaId = (Guid?)k.Area, optional, optionalPrice = optional ? (long?)4500 : null,
                items = new[] { new { catalogItemId = k.Item, perTier = k.Tiers.Select((t, i) => new { tierId = t, quantity = i + 2, qualityNote = (string?)null }).ToArray() } },
            },
        },
    };

    private static object[] PriceBody(Catalog k) => k.Tiers.SelectMany((t, i) => new object[]
    {
        new { part = "INTERIOR", tierId = t, basePrice = 39000 + i * 1000, extraRoomPrice = (long?)9500 },
        new { part = "EXTERIOR", tierId = t, basePrice = 29000 + i * 1000, extraRoomPrice = (long?)null },
    }).ToArray();

    private static async Task<Guid> CompletePackage(HttpClient c, Catalog k, string name = "Fall Cozy Home")
    {
        var id = await PostId(c, "/api/v1/admin/packages", PackageBody(k, name));
        (await c.PutAsJsonAsync($"/api/v1/admin/packages/{id}/parts/INTERIOR", InteriorBody(k))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.PutAsJsonAsync($"/api/v1/admin/packages/{id}/parts/EXTERIOR", ExteriorBody(k))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.PutAsJsonAsync($"/api/v1/admin/packages/{id}/prices", PriceBody(k))).StatusCode.Should().Be(HttpStatusCode.OK);
        return id;
    }

    // ---- authorization ------------------------------------------------------------------------------------------

    [Fact]
    public async Task Packages_WhenNoToken_ShouldReturn401()
    {
        using var app = NewApp();

        var res = await app.CreateClient().GetAsync("/api/v1/admin/packages");

        res.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await Json(res)).GetProperty("code").GetString().Should().Be("UNAUTHENTICATED");
    }

    [Theory]
    [InlineData(StaffRole.LocationAdmin)]
    [InlineData(StaffRole.LocationCrewManager)]
    public async Task Packages_WhenNotCentralAdmin_ShouldReturn403ForEveryRoute(StaffRole role)
    {
        using var app = NewApp();
        Seed(app, role, "loc@spark.example", Guid.NewGuid());
        var c = await SignedIn(app, "loc@spark.example");
        var id = Guid.NewGuid();

        (await c.GetAsync("/api/v1/admin/packages")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await c.GetAsync($"/api/v1/admin/packages/{id}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await c.PostAsJsonAsync("/api/v1/admin/packages", new { name = "x" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await c.PutAsJsonAsync($"/api/v1/admin/packages/{id}", new { name = "x" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await c.PutAsJsonAsync($"/api/v1/admin/packages/{id}/parts/INTERIOR", new { scopes = Array.Empty<object>() })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await c.PutAsJsonAsync($"/api/v1/admin/packages/{id}/prices", Array.Empty<object>())).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await c.PostAsync($"/api/v1/admin/packages/{id}/publish", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await c.PostAsync($"/api/v1/admin/packages/{id}/retire", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    // ---- AC-020 / AC-022 ----------------------------------------------------------------------------------------

    [Fact]
    public async Task PostPackage_WhenValid_ShouldCreateDraftWithTwoPartsAndAudit()
    {
        using var app = NewApp();
        var c = await Central(app);
        var k = await SeedCatalog(c);

        var res = await c.PostAsJsonAsync("/api/v1/admin/packages", PackageBody(k));

        res.StatusCode.Should().Be(HttpStatusCode.Created);
        var b = await Json(res);
        b.GetProperty("status").GetString().Should().Be("DRAFT");
        b.GetProperty("version").GetInt32().Should().Be(1);
        b.GetProperty("defaultRooms").GetInt32().Should().Be(3);
        b.GetProperty("maxRooms").GetInt32().Should().Be(8);
        b.GetProperty("parts").EnumerateArray().Select(p => p.GetProperty("kind").GetString()).Should().Equal("INTERIOR", "EXTERIOR");
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
        (await db.Set<PackageAuditEntry>().Where(a => a.PackageId == b.GetProperty("id").GetGuid()).Select(a => a.Action).ToListAsync()).Should().Equal("CREATED");
    }

    [Theory]
    [InlineData("Spring")]
    [InlineData("Christmas")]
    [InlineData("Summer")]
    public async Task PostPackage_WhenOtherCollections_ShouldBeAccepted(string collection)
    {
        using var app = NewApp();
        var c = await Central(app);
        var k = await SeedCatalog(c);

        (await c.PostAsJsonAsync("/api/v1/admin/packages", PackageBody(k, collection: collection))).StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task PostPackage_WhenInvalid_ShouldReturn400WithFieldErrors()
    {
        using var app = NewApp();
        var c = await Central(app);
        var k = await SeedCatalog(c);

        var res = await c.PostAsJsonAsync("/api/v1/admin/packages", PackageBody(k, name: "", collection: "Easter", rooms: 5, max: 2));

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var errors = (await Json(res)).GetProperty("errors");
        errors.TryGetProperty("name", out _).Should().BeTrue();
        errors.TryGetProperty("collection", out _).Should().BeTrue();
        errors.TryGetProperty("maxRooms", out _).Should().BeTrue();
        (await c.PostAsJsonAsync("/api/v1/admin/packages", (object?)null!)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task PutPackage_WhenRoomSettingsChange_ShouldPersistAndBumpVersion()
    {
        using var app = NewApp();
        var c = await Central(app);
        var k = await SeedCatalog(c);
        var id = await PostId(c, "/api/v1/admin/packages", PackageBody(k));

        var res = await c.PutAsJsonAsync($"/api/v1/admin/packages/{id}", PackageBody(k, rooms: 4, max: 10));

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var b = await Json(await c.GetAsync($"/api/v1/admin/packages/{id}"));
        b.GetProperty("defaultRooms").GetInt32().Should().Be(4);
        b.GetProperty("maxRooms").GetInt32().Should().Be(10);
        b.GetProperty("version").GetInt32().Should().Be(2);
    }

    [Fact]
    public async Task GetPackage_WhenUnknown_ShouldReturn404AndListShowsStatus()
    {
        using var app = NewApp();
        var c = await Central(app);
        var k = await SeedCatalog(c);
        await PostId(c, "/api/v1/admin/packages", PackageBody(k));

        (await c.GetAsync($"/api/v1/admin/packages/{Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await c.PutAsJsonAsync($"/api/v1/admin/packages/{Guid.NewGuid()}", PackageBody(k))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        var list = (await Json(await c.GetAsync("/api/v1/admin/packages"))).GetProperty("packages");
        list.GetArrayLength().Should().Be(1);
        list[0].GetProperty("status").GetString().Should().Be("DRAFT");
    }

    // ---- AC-021 / AC-023 ----------------------------------------------------------------------------------------

    [Fact]
    public async Task PutPart_WhenItemsPerTier_ShouldReturnSameQuantitiesInDetail()
    {
        using var app = NewApp();
        var c = await Central(app);
        var k = await SeedCatalog(c);
        var id = await PostId(c, "/api/v1/admin/packages", PackageBody(k));

        var res = await c.PutAsJsonAsync($"/api/v1/admin/packages/{id}/parts/INTERIOR", InteriorBody(k));

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var detail = await Json(await c.GetAsync($"/api/v1/admin/packages/{id}"));
        var interior = detail.GetProperty("parts")[0];
        interior.GetProperty("scopes")[0].GetProperty("roomTypeId").GetGuid().Should().Be(k.Room);
        var perTier = interior.GetProperty("scopes")[0].GetProperty("items")[0].GetProperty("perTier").EnumerateArray().ToList();
        perTier.Select(t => t.GetProperty("quantity").GetInt32()).Should().Equal(1, 2, 3);
        perTier.Select(t => t.GetProperty("qualityNote").GetString()).Should().Equal("Fresh 0", "Fresh 1", "Fresh 2");
        perTier.Select(t => t.GetProperty("tierId").GetGuid()).Should().BeEquivalentTo(k.Tiers);
        detail.GetProperty("parts")[1].GetProperty("scopes").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task PutPart_WhenExteriorAreaOptional_ShouldStoreOptionalAndPrice()
    {
        using var app = NewApp();
        var c = await Central(app);
        var k = await SeedCatalog(c);
        var id = await PostId(c, "/api/v1/admin/packages", PackageBody(k));

        (await c.PutAsJsonAsync($"/api/v1/admin/packages/{id}/parts/exterior", ExteriorBody(k, optional: true))).StatusCode.Should().Be(HttpStatusCode.OK);

        var scope = (await Json(await c.GetAsync($"/api/v1/admin/packages/{id}"))).GetProperty("parts")[1].GetProperty("scopes")[0];
        scope.GetProperty("areaId").GetGuid().Should().Be(k.Area);
        scope.GetProperty("optional").GetBoolean().Should().BeTrue();
        scope.GetProperty("optionalPrice").GetInt64().Should().Be(4500);
    }

    [Fact]
    public async Task PutPart_WhenReplacedTwice_ShouldKeepOnlyLatestItems()
    {
        using var app = NewApp();
        var c = await Central(app);
        var k = await SeedCatalog(c);
        var id = await PostId(c, "/api/v1/admin/packages", PackageBody(k));
        await c.PutAsJsonAsync($"/api/v1/admin/packages/{id}/parts/INTERIOR", InteriorBody(k));

        (await c.PutAsJsonAsync($"/api/v1/admin/packages/{id}/parts/INTERIOR", InteriorBody(k, [1]))).StatusCode.Should().Be(HttpStatusCode.OK);

        var perTier = (await Json(await c.GetAsync($"/api/v1/admin/packages/{id}"))).GetProperty("parts")[0].GetProperty("scopes")[0]
            .GetProperty("items")[0].GetProperty("perTier");
        perTier.GetArrayLength().Should().Be(1);
        perTier[0].GetProperty("quantity").GetInt32().Should().Be(2);
    }

    [Fact]
    public async Task PutPart_WhenInvalid_ShouldReturn400Or404()
    {
        using var app = NewApp();
        var c = await Central(app);
        var k = await SeedCatalog(c);
        var id = await PostId(c, "/api/v1/admin/packages", PackageBody(k));

        (await c.PutAsJsonAsync($"/api/v1/admin/packages/{id}/parts/ATTIC", InteriorBody(k))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await c.PutAsJsonAsync($"/api/v1/admin/packages/{id}/parts/INTERIOR", new { scopes = (object?)null })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var unknownItem = new { scopes = new[] { new { roomTypeId = (Guid?)k.Room, optional = false, items = new[] { new { catalogItemId = Guid.NewGuid(), perTier = new[] { new { tierId = k.Tiers[0], quantity = 1 } } } } } } };
        var res = await c.PutAsJsonAsync($"/api/v1/admin/packages/{id}/parts/INTERIOR", unknownItem);
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Json(res)).GetProperty("errors").TryGetProperty("scopes[0].items[0].catalogItemId", out _).Should().BeTrue();
        var zeroQty = new { scopes = new[] { new { roomTypeId = (Guid?)k.Room, optional = false, items = new[] { new { catalogItemId = k.Item, perTier = new[] { new { tierId = k.Tiers[0], quantity = 0 } } } } } } };
        (await c.PutAsJsonAsync($"/api/v1/admin/packages/{id}/parts/INTERIOR", zeroQty)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await c.PutAsJsonAsync($"/api/v1/admin/packages/{Guid.NewGuid()}/parts/INTERIOR", InteriorBody(k))).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ---- AC-024 -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task PutPrices_WhenSavedTwice_ShouldKeepSeparateVersionedRowsPerPart()
    {
        using var app = NewApp();
        var c = await Central(app);
        var k = await SeedCatalog(c);
        var id = await PostId(c, "/api/v1/admin/packages", PackageBody(k));
        await c.PutAsJsonAsync($"/api/v1/admin/packages/{id}/prices", PriceBody(k));

        var res = await c.PutAsJsonAsync($"/api/v1/admin/packages/{id}/prices",
            new[] { new { part = "INTERIOR", tierId = k.Tiers[0], basePrice = 45000L, extraRoomPrice = (long?)10000, effectiveFrom = (DateTimeOffset?)DateTimeOffset.UtcNow.AddDays(30) } });

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var prices = (await Json(res)).GetProperty("prices").EnumerateArray().ToList();
        prices.Should().HaveCount(7);
        var interiorEssential = prices.Where(p => p.GetProperty("part").GetString() == "INTERIOR" && p.GetProperty("tierId").GetGuid() == k.Tiers[0]).ToList();
        interiorEssential.Select(p => p.GetProperty("version").GetInt32()).Should().Equal(1, 2);
        interiorEssential.Select(p => p.GetProperty("basePrice").GetInt64()).Should().Equal(39000, 45000);
        prices.Where(p => p.GetProperty("part").GetString() == "EXTERIOR").Should().OnlyContain(p => p.GetProperty("extraRoomPrice").ValueKind == JsonValueKind.Null);
    }

    [Fact]
    public async Task PutPrices_WhenInvalid_ShouldReturn400()
    {
        using var app = NewApp();
        var c = await Central(app);
        var k = await SeedCatalog(c);
        var id = await PostId(c, "/api/v1/admin/packages", PackageBody(k));

        (await c.PutAsJsonAsync($"/api/v1/admin/packages/{id}/prices", new[] { new { part = "INTERIOR", tierId = k.Tiers[0], basePrice = 0L } })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await c.PutAsJsonAsync($"/api/v1/admin/packages/{id}/prices", new[] { new { part = "EXTERIOR", tierId = k.Tiers[0], basePrice = 100L, extraRoomPrice = 5L } })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await c.PutAsJsonAsync($"/api/v1/admin/packages/{id}/prices", new[] { new { part = "ATTIC", tierId = k.Tiers[0], basePrice = 100L } })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await c.PutAsJsonAsync($"/api/v1/admin/packages/{id}/prices", Array.Empty<object>())).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await c.PutAsJsonAsync($"/api/v1/admin/packages/{Guid.NewGuid()}/prices", PriceBody(k))).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ---- AC-025 -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Publish_WhenComplete_ShouldPublishAndAudit()
    {
        using var app = NewApp();
        var c = await Central(app);
        var k = await SeedCatalog(c);
        var id = await CompletePackage(c, k);

        var res = await c.PostAsync($"/api/v1/admin/packages/{id}/publish", null);

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Json(res)).GetProperty("status").GetString().Should().Be("PUBLISHED");
        using var scope = app.Services.CreateScope();
        var published = await scope.ServiceProvider.GetRequiredService<IPackageService>().ListPublishedAsync();
        published.Should().ContainSingle(p => p.Id == id);
        var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
        (await db.Set<PackageAuditEntry>().Where(a => a.PackageId == id).OrderBy(a => a.Version).Select(a => a.Action).ToListAsync()).Last().Should().Be("PUBLISHED");
    }

    [Fact]
    public async Task Publish_WhenIncomplete_ShouldReturn422WithMissingListAndStayDraft()
    {
        using var app = NewApp();
        var c = await Central(app);
        var k = await SeedCatalog(c);
        var id = await PostId(c, "/api/v1/admin/packages", new { name = "Bare", collection = "Fall", defaultRooms = 3, maxRooms = 8 });
        await c.PutAsJsonAsync($"/api/v1/admin/packages/{id}/parts/INTERIOR", InteriorBody(k, [0, 1]));

        var res = await c.PostAsync($"/api/v1/admin/packages/{id}/publish", null);

        res.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        var body = await Json(res);
        body.GetProperty("code").GetString().Should().Be("PACKAGE_INCOMPLETE");
        var missing = body.GetProperty("missing").EnumerateArray().Select(m => m.GetString()).ToList();
        missing.Should().Contain("Interior: items for Premium").And.Contain("Exterior: items for Essential").And.Contain("Exterior: price for Premium")
            .And.Contain("Image alt text").And.Contain("Seasonal window");
        (await Json(await c.GetAsync($"/api/v1/admin/packages/{id}"))).GetProperty("status").GetString().Should().Be("DRAFT");
    }

    [Fact]
    public async Task Publish_WhenAlreadyPublishedOrUnknown_ShouldReturn409Or404()
    {
        using var app = NewApp();
        var c = await Central(app);
        var k = await SeedCatalog(c);
        var id = await CompletePackage(c, k);
        await c.PostAsync($"/api/v1/admin/packages/{id}/publish", null);

        var again = await c.PostAsync($"/api/v1/admin/packages/{id}/publish", null);

        again.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await Json(again)).GetProperty("code").GetString().Should().Be("INVALID_STATE");
        (await c.PostAsync($"/api/v1/admin/packages/{Guid.NewGuid()}/publish", null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task EditPublished_WhenItWouldBecomeIncomplete_ShouldReturn422AndKeepContents()
    {
        using var app = NewApp();
        var c = await Central(app);
        var k = await SeedCatalog(c);
        var id = await CompletePackage(c, k);
        await c.PostAsync($"/api/v1/admin/packages/{id}/publish", null);

        var res = await c.PutAsJsonAsync($"/api/v1/admin/packages/{id}/parts/INTERIOR", InteriorBody(k, [0]));

        res.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        var perTier = (await Json(await c.GetAsync($"/api/v1/admin/packages/{id}"))).GetProperty("parts")[0].GetProperty("scopes")[0].GetProperty("items")[0].GetProperty("perTier");
        perTier.GetArrayLength().Should().Be(3);
    }

    // ---- AC-026 -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Retire_WhenPublished_ShouldHideFromCatalogButKeepDetail()
    {
        using var app = NewApp();
        var c = await Central(app);
        var k = await SeedCatalog(c);
        var id = await CompletePackage(c, k);
        await c.PostAsync($"/api/v1/admin/packages/{id}/publish", null);

        var res = await c.PostAsync($"/api/v1/admin/packages/{id}/retire", null);

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Json(res)).GetProperty("status").GetString().Should().Be("RETIRED");
        using var scope = app.Services.CreateScope();
        (await scope.ServiceProvider.GetRequiredService<IPackageService>().ListPublishedAsync()).Should().BeEmpty();
        (await Json(await c.GetAsync($"/api/v1/admin/packages/{id}"))).GetProperty("status").GetString().Should().Be("RETIRED");
        (await c.PutAsJsonAsync($"/api/v1/admin/packages/{id}", PackageBody(k))).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await c.PostAsync($"/api/v1/admin/packages/{id}/publish", null)).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Retire_WhenDraftOrUnknown_ShouldReturn409Or404()
    {
        using var app = NewApp();
        var c = await Central(app);
        var k = await SeedCatalog(c);
        var id = await PostId(c, "/api/v1/admin/packages", PackageBody(k));

        (await c.PostAsync($"/api/v1/admin/packages/{id}/retire", null)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await c.PostAsync($"/api/v1/admin/packages/{Guid.NewGuid()}/retire", null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ---- ITEM_IN_USE / ROOM_TYPE_IN_USE wired from the package side (no edit to US-007/US-008 files) ------------

    [Fact]
    public async Task RetireItem_WhenUsedByPublishedPackage_ShouldReturn409ItemInUseThenAllowAfterPackageRetired()
    {
        using var app = NewApp();
        var c = await Central(app);
        var k = await SeedCatalog(c);
        var id = await CompletePackage(c, k, "Fall Cozy Home");
        await c.PostAsync($"/api/v1/admin/packages/{id}/publish", null);
        var retireItem = new { sku = "WREATH-1", name = "Wreath", category = "Door", unit = "each", active = false };

        var blocked = await c.PutAsJsonAsync($"/api/v1/admin/items/{k.Item}", retireItem);

        blocked.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var body = await Json(blocked);
        body.GetProperty("code").GetString().Should().Be("ITEM_IN_USE");
        body.GetProperty("packages")[0].GetProperty("name").GetString().Should().Be("Fall Cozy Home");

        await c.PostAsync($"/api/v1/admin/packages/{id}/retire", null);
        (await c.PutAsJsonAsync($"/api/v1/admin/items/{k.Item}", retireItem)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task RetireItem_WhenOnlyUsedByDraftPackage_ShouldBeAllowed()
    {
        using var app = NewApp();
        var c = await Central(app);
        var k = await SeedCatalog(c);
        await CompletePackage(c, k);

        (await c.PutAsJsonAsync($"/api/v1/admin/items/{k.Item}", new { sku = "WREATH-1", name = "Wreath", category = "Door", unit = "each", active = false }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task DeactivateRoomTypeAndArea_WhenUsedByPublishedPackage_ShouldReturn409InUse()
    {
        using var app = NewApp();
        var c = await Central(app);
        var k = await SeedCatalog(c);
        var id = await CompletePackage(c, k);
        await c.PostAsync($"/api/v1/admin/packages/{id}/publish", null);

        var room = await c.PutAsJsonAsync($"/api/v1/admin/room-types/{k.Room}", new { name = "Living room", active = false });
        var area = await c.PutAsJsonAsync($"/api/v1/admin/exterior-areas/{k.Area}", new { name = "Porch", active = false });

        room.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await Json(room)).GetProperty("code").GetString().Should().Be("ROOM_TYPE_IN_USE");
        area.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await Json(area)).GetProperty("packages").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public void Wiring_WhenHostBuilt_ShouldResolvePackageAwareServicesForTheFrozenCatalogPorts()
    {
        using var app = NewApp();
        using var scope = app.Services.CreateScope();

        scope.ServiceProvider.GetRequiredService<ICatalogItemService>().Should().BeOfType<PackageAwareCatalogItemService>();
        scope.ServiceProvider.GetRequiredService<ITierService>().Should().BeOfType<PackageAwareTierService>();
    }
}
