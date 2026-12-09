using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Spark.Api.Tests.Health;
using Spark.Application.Catalog;
using Spark.Application.Identity;
using Spark.Domain.Authorization;
using Spark.Domain.Catalog;
using Spark.Infrastructure.Persistence;

namespace Spark.Api.Tests.Catalog;

public class TierApiTests
{
    private const string Password = "Correct-Horse-9";

    private static SparkApiFactory NewApp() => new("InMemory", "tiers-" + Guid.NewGuid());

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

    private static async Task<Guid> CreateItem(HttpClient c, string sku = "LIGHT-1")
    {
        var res = await c.PostAsJsonAsync("/api/v1/admin/items", new { sku, name = "Light timer", category = "Lighting", unit = "each" });
        res.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await Json(res)).GetProperty("id").GetGuid();
    }

    // ---- AC-017 -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task GetTiers_WhenCentralAdmin_ShouldReturnThreeFixedTiersInOrder()
    {
        using var app = NewApp();
        var c = await Central(app);

        var body = await Json(await c.GetAsync("/api/v1/admin/tiers"));

        body.GetProperty("tiers").EnumerateArray().Select(t => t.GetProperty("name").GetString()).Should().Equal("Essential", "Signature", "Premium");
        (await Json(await c.GetAsync("/api/v1/admin/tiers"))).GetProperty("tiers").GetArrayLength().Should().Be(3);
    }

    [Fact]
    public async Task PutTier_WhenValid_ShouldSaveVersionAndAudit()
    {
        using var app = NewApp();
        var c = await Central(app);
        var id = (await Json(await c.GetAsync("/api/v1/admin/tiers"))).GetProperty("tiers")[2].GetProperty("id").GetGuid();

        var res = await c.PutAsJsonAsync($"/api/v1/admin/tiers/{id}", new { name = "Premium", description = "Full styling", qualityRules = "Fresh greenery only" });

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var b = await Json(res);
        b.GetProperty("qualityRules").GetString().Should().Be("Fresh greenery only");
        b.GetProperty("version").GetInt32().Should().Be(2);
        b.GetProperty("code").GetString().Should().Be("PREMIUM");
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
        (await db.Set<CatalogConfigAuditEntry>().Where(a => a.EntityId == id).OrderBy(a => a.Version).Select(a => a.Action).ToListAsync())
            .Should().Equal("CREATED", "UPDATED");
    }

    [Fact]
    public async Task PutAndPostTier_WhenInvalidUnknownOrExisting_ShouldReturnErrors()
    {
        using var app = NewApp();
        var c = await Central(app);
        var id = (await Json(await c.GetAsync("/api/v1/admin/tiers"))).GetProperty("tiers")[0].GetProperty("id").GetGuid();

        var bad = await c.PutAsJsonAsync($"/api/v1/admin/tiers/{id}", new { name = "" });
        bad.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Json(bad)).GetProperty("errors").TryGetProperty("name", out _).Should().BeTrue();
        (await c.PutAsJsonAsync($"/api/v1/admin/tiers/{Guid.NewGuid()}", new { name = "x" })).StatusCode.Should().Be(HttpStatusCode.NotFound);
        var dup = await c.PostAsJsonAsync("/api/v1/admin/tiers", new { code = "ESSENTIAL", name = "Essential" });
        dup.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await Json(dup)).GetProperty("code").GetString().Should().Be("TIER_EXISTS");
        (await c.PostAsJsonAsync("/api/v1/admin/tiers", new { code = "GOLD", name = "Gold" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await c.PostAsync("/api/v1/admin/tiers", JsonContent.Create<object?>(null))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    // ---- AC-019 -------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("room-types", "roomTypes", "Living room")]
    [InlineData("exterior-areas", "exteriorAreas", "Porch")]
    public async Task RoomTypesAndAreas_WhenCentralAdmin_ShouldCreateListRenameAndDeactivate(string path, string key, string name)
    {
        using var app = NewApp();
        var c = await Central(app);

        var created = await c.PostAsJsonAsync($"/api/v1/admin/{path}", new { name });
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var id = (await Json(created)).GetProperty("id").GetGuid();
        (await c.PostAsJsonAsync($"/api/v1/admin/{path}", new { name = name.ToUpperInvariant() })).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await c.PostAsJsonAsync($"/api/v1/admin/{path}", new { name = "" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var put = await c.PutAsJsonAsync($"/api/v1/admin/{path}/{id}", new { name = name + " 2", active = false });

        put.StatusCode.Should().Be(HttpStatusCode.OK);
        var list = (await Json(await c.GetAsync($"/api/v1/admin/{path}"))).GetProperty(key);
        list.GetArrayLength().Should().Be(1);
        list[0].GetProperty("active").GetBoolean().Should().BeFalse();
        list[0].GetProperty("name").GetString().Should().Be(name + " 2");
        (await c.PutAsJsonAsync($"/api/v1/admin/{path}/{Guid.NewGuid()}", new { name = "x" })).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task RoomTypes_WhenOtherKindId_ShouldReturn404()
    {
        using var app = NewApp();
        var c = await Central(app);
        var id = (await Json(await c.PostAsJsonAsync("/api/v1/admin/room-types", new { name = "Bedroom" }))).GetProperty("id").GetGuid();

        (await c.PutAsJsonAsync($"/api/v1/admin/exterior-areas/{id}", new { name = "Bedroom" })).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task RoomTypes_WhenDeactivatingTypeUsedByPublishedPackage_ShouldReturn409InUse()
    {
        using var app = NewApp();
        var pkg = Guid.NewGuid();
        using var stubbed = app.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            s.Remove(s.Single(d => d.ServiceType == typeof(ITierRepository)));
            s.AddScoped<ITierRepository>(sp => new UsageStub(ActivatorUtilities.CreateInstance<Spark.Infrastructure.Catalog.TierRepository>(sp), pkg));
        }));
        Seed(stubbed, StaffRole.CentralAdmin, "central@spark.example");
        var c = await SignedIn(stubbed, "central@spark.example");
        var id = (await Json(await c.PostAsJsonAsync("/api/v1/admin/room-types", new { name = "Hallway" }))).GetProperty("id").GetGuid();

        var res = await c.PutAsJsonAsync($"/api/v1/admin/room-types/{id}", new { name = "Hallway", active = false });

        res.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var body = await Json(res);
        body.GetProperty("code").GetString().Should().Be("ROOM_TYPE_IN_USE");
        body.GetProperty("packages")[0].GetProperty("id").GetGuid().Should().Be(pkg);
    }

    private sealed class UsageStub(Spark.Infrastructure.Catalog.TierRepository inner, Guid pkg) : ITierRepository
    {
        public Task<IReadOnlyList<Tier>> ListTiersAsync(CancellationToken ct = default) => inner.ListTiersAsync(ct);
        public Task<Tier?> FindTierAsync(Guid id, CancellationToken ct = default) => inner.FindTierAsync(id, ct);
        public Task AddTiersAsync(IReadOnlyList<(Tier Tier, CatalogConfigAuditEntry Audit)> t, CancellationToken ct = default) => inner.AddTiersAsync(t, ct);
        public Task SaveTierAsync(Tier t, CatalogConfigAuditEntry a, CancellationToken ct = default) => inner.SaveTierAsync(t, a, ct);
        public Task<IReadOnlyList<RoomType>> ListRoomTypesAsync(AreaKind k, CancellationToken ct = default) => inner.ListRoomTypesAsync(k, ct);
        public Task<RoomType?> FindRoomTypeAsync(Guid id, AreaKind k, CancellationToken ct = default) => inner.FindRoomTypeAsync(id, k, ct);
        public Task<bool> RoomTypeNameExistsAsync(AreaKind k, string n, Guid? e, CancellationToken ct = default) => inner.RoomTypeNameExistsAsync(k, n, e, ct);
        public Task AddRoomTypeAsync(RoomType r, CatalogConfigAuditEntry a, CancellationToken ct = default) => inner.AddRoomTypeAsync(r, a, ct);
        public Task SaveRoomTypeAsync(RoomType r, CatalogConfigAuditEntry a, CancellationToken ct = default) => inner.SaveRoomTypeAsync(r, a, ct);
        public Task<IReadOnlyList<PackageRef>> PublishedPackagesUsingRoomTypeAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<PackageRef>>([new(pkg, "Classic Holiday")]);
        public Task<IReadOnlyList<AddOn>> ListAddOnsAsync(CancellationToken ct = default) => inner.ListAddOnsAsync(ct);
        public Task<AddOn?> FindAddOnAsync(Guid id, CancellationToken ct = default) => inner.FindAddOnAsync(id, ct);
        public Task<CatalogItem?> FindCatalogItemAsync(Guid id, CancellationToken ct = default) => inner.FindCatalogItemAsync(id, ct);
        public Task<bool> AddOnExistsForItemAsync(Guid i, Guid? e, CancellationToken ct = default) => inner.AddOnExistsForItemAsync(i, e, ct);
        public Task AddAddOnAsync(AddOn a, CatalogConfigAuditEntry au, CancellationToken ct = default) => inner.AddAddOnAsync(a, au, ct);
        public Task SaveAddOnAsync(AddOn a, CatalogConfigAuditEntry au, CancellationToken ct = default) => inner.SaveAddOnAsync(a, au, ct);
        public Task<IReadOnlyList<AddOn>> AddOnsAllowedForPackageAsync(Guid p, CancellationToken ct = default) => inner.AddOnsAllowedForPackageAsync(p, ct);
    }

    // ---- AC-018 -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task AddOns_WhenCentralAdmin_ShouldCreateUpdatePackagesAndOfferOnlyForAllowedPackages()
    {
        using var app = NewApp();
        var c = await Central(app);
        var item = await CreateItem(c);
        var p1 = Guid.NewGuid();
        var p2 = Guid.NewGuid();

        var created = await c.PostAsJsonAsync("/api/v1/admin/addons", new { catalogItemId = item, price = 2500, maxQuantity = 4, packageIds = new[] { p1 } });

        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var b = await Json(created);
        var id = b.GetProperty("id").GetGuid();
        b.GetProperty("price").GetInt64().Should().Be(2500);
        b.GetProperty("packageIds").EnumerateArray().Select(x => x.GetGuid()).Should().Equal(p1);

        var put = await c.PutAsJsonAsync($"/api/v1/admin/addons/{id}", new { catalogItemId = item, price = 3000, maxQuantity = 2, packageIds = new[] { p2, p1 } });
        put.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Json(put)).GetProperty("version").GetInt32().Should().Be(2);
        var put2 = await c.PutAsJsonAsync($"/api/v1/admin/addons/{id}", new { price = 3000, maxQuantity = 2, packageIds = new[] { p2 } });
        (await Json(put2)).GetProperty("packageIds").GetArrayLength().Should().Be(1);

        (await Json(await c.GetAsync($"/api/v1/admin/addons/{id}"))).GetProperty("maxQuantity").GetInt32().Should().Be(2);
        (await Json(await c.GetAsync("/api/v1/admin/addons"))).GetProperty("addOns").GetArrayLength().Should().Be(1);

        using var scope = app.Services.CreateScope();
        var svc = scope.ServiceProvider.GetRequiredService<ITierService>();
        (await svc.AddOnsForPackageAsync(p2)).Should().ContainSingle();
        (await svc.AddOnsForPackageAsync(p1)).Should().BeEmpty();
        var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
        (await db.Set<CatalogConfigAuditEntry>().Where(a => a.EntityId == id).CountAsync()).Should().Be(3);
    }

    [Fact]
    public async Task AddOns_WhenInvalidDuplicateOrUnknown_ShouldReturnErrors()
    {
        using var app = NewApp();
        var c = await Central(app);
        var item = await CreateItem(c);

        var bad = await c.PostAsJsonAsync("/api/v1/admin/addons", new { catalogItemId = Guid.NewGuid(), price = 0, maxQuantity = 0 });
        bad.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var errors = (await Json(bad)).GetProperty("errors");
        foreach (var f in new[] { "catalogItemId", "price", "maxQuantity" }) errors.TryGetProperty(f, out _).Should().BeTrue(f);
        (await c.PostAsync("/api/v1/admin/addons", JsonContent.Create<object?>(null))).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        await c.PostAsJsonAsync("/api/v1/admin/addons", new { catalogItemId = item, price = 100, maxQuantity = 1 });
        var dup = await c.PostAsJsonAsync("/api/v1/admin/addons", new { catalogItemId = item, price = 200, maxQuantity = 1 });
        dup.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await Json(dup)).GetProperty("code").GetString().Should().Be("ADDON_EXISTS");
        (await c.GetAsync($"/api/v1/admin/addons/{Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await c.PutAsJsonAsync($"/api/v1/admin/addons/{Guid.NewGuid()}", new { price = 1, maxQuantity = 1 })).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ---- authorization ------------------------------------------------------------------------------------------

    public static TheoryData<string, string> Routes => new()
    {
        { "GET", "tiers" }, { "POST", "tiers" }, { "GET", "room-types" }, { "POST", "room-types" },
        { "GET", "exterior-areas" }, { "POST", "exterior-areas" }, { "GET", "addons" }, { "POST", "addons" },
    };

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task AdminConfig_WhenNoToken_ShouldReturn401(string method, string path)
    {
        using var app = NewApp();
        var res = await app.CreateClient().SendAsync(new HttpRequestMessage(new HttpMethod(method), $"/api/v1/admin/{path}"));
        res.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(StaffRole.LocationAdmin)]
    [InlineData(StaffRole.LocationCrewManager)]
    public async Task AdminConfig_WhenLocationStaff_ShouldReturn403ForReadAndWrite(StaffRole role)
    {
        using var app = NewApp();
        var central = await Central(app);
        var tierId = (await Json(await central.GetAsync("/api/v1/admin/tiers"))).GetProperty("tiers")[0].GetProperty("id").GetGuid();
        Seed(app, role, "loc@spark.example", Guid.NewGuid());
        var c = await SignedIn(app, "loc@spark.example");

        (await c.GetAsync("/api/v1/admin/tiers")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await c.PutAsJsonAsync($"/api/v1/admin/tiers/{tierId}", new { name = "Hacked" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await c.PostAsJsonAsync("/api/v1/admin/room-types", new { name = "Hack" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await c.PostAsJsonAsync("/api/v1/admin/exterior-areas", new { name = "Hack" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await c.GetAsync("/api/v1/admin/addons")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await c.PostAsJsonAsync("/api/v1/admin/addons", new { catalogItemId = Guid.NewGuid(), price = 1, maxQuantity = 1 })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Json(await central.GetAsync("/api/v1/admin/tiers"))).GetProperty("tiers")[0].GetProperty("name").GetString().Should().Be("Essential");
        (await Json(await central.GetAsync("/api/v1/admin/room-types"))).GetProperty("roomTypes").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task AdminConfig_WhenCustomerToken_ShouldReturn403()
    {
        using var app = NewApp();
        var c = app.CreateClient();
        var email = $"cust-{Guid.NewGuid():N}@example.com";
        await c.PostAsJsonAsync("/api/v1/auth/register", new { email, password = Password, name = "Jordan" });
        var s = await c.PostAsJsonAsync("/api/v1/auth/signin", new { email, password = Password });
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await Json(s)).GetProperty("accessToken").GetString());

        (await c.GetAsync("/api/v1/admin/tiers")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await c.GetAsync("/api/v1/admin/addons")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
