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
using Spark.Domain.Catalog;
using Spark.Infrastructure.Persistence;

namespace Spark.Api.Tests.Catalog;

public class CatalogItemApiTests
{
    private const string Password = "Correct-Horse-9";

    private static SparkApiFactory NewApp() => new("InMemory", "items-" + Guid.NewGuid());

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

    private static object Body(string sku = "WREATH-01", string name = "Wreath", bool? active = null) => new
    {
        sku, name, category = "Door", unit = "each", description = "Door wreath",
        imageUrl = "https://cdn.example.com/w.jpg", imageAlt = "A pine wreath", active,
    };

    private static async Task<Guid> Create(HttpClient c, string sku = "WREATH-01", string name = "Wreath")
    {
        var res = await c.PostAsJsonAsync("/api/v1/admin/items", Body(sku, name));
        res.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await Json(res)).GetProperty("id").GetGuid();
    }

    // ---- AC-014 -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task PostAndPut_WhenCentralAdmin_ShouldSaveVersionedItemAndWriteAudit()
    {
        using var app = NewApp();
        var c = await Central(app);

        var id = await Create(c);
        var put = await c.PutAsJsonAsync($"/api/v1/admin/items/{id}", Body(name: "Big wreath"));

        put.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await Json(put);
        body.GetProperty("version").GetInt32().Should().Be(2);
        body.GetProperty("sku").GetString().Should().Be("WREATH-01");
        body.GetProperty("imageAlt").GetString().Should().Be("A pine wreath");
        (await Json(await c.GetAsync($"/api/v1/admin/items/{id}"))).GetProperty("name").GetString().Should().Be("Big wreath");
        (await Json(await c.GetAsync("/api/v1/admin/items"))).GetProperty("items").GetArrayLength().Should().Be(1);

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
        (await db.Set<CatalogItemVersion>().OrderBy(v => v.Version).Select(v => v.Name).ToListAsync()).Should().Equal("Wreath", "Big wreath");
        (await db.Set<CatalogItemAuditEntry>().OrderBy(a => a.Version).Select(a => a.Action).ToListAsync()).Should().Equal("CREATED", "UPDATED");
    }

    [Fact]
    public async Task Post_WhenInvalidOrNullBody_ShouldReturn400WithFieldErrors()
    {
        using var app = NewApp();
        var c = await Central(app);

        var res = await c.PostAsJsonAsync("/api/v1/admin/items", new { sku = "", name = "", category = "x", unit = "", imageUrl = "https://a.example/i.png" });

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var errors = (await Json(res)).GetProperty("errors");
        foreach (var f in new[] { "sku", "name", "category", "unit", "imageAlt" }) errors.TryGetProperty(f, out _).Should().BeTrue(f);
        (await c.PostAsync("/api/v1/admin/items", JsonContent.Create<object?>(null))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task GetAndPut_WhenUnknownId_ShouldReturn404()
    {
        using var app = NewApp();
        var c = await Central(app);
        (await c.GetAsync($"/api/v1/admin/items/{Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await c.PutAsJsonAsync($"/api/v1/admin/items/{Guid.NewGuid()}", Body())).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ---- AC-015 -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Post_WhenSkuExists_ShouldReturn422SkuExistsAndSaveNothing()
    {
        using var app = NewApp();
        var c = await Central(app);
        await Create(c);

        var res = await c.PostAsJsonAsync("/api/v1/admin/items", Body(sku: "wreath-01", name: "Duplicate"));

        res.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await Json(res)).GetProperty("code").GetString().Should().Be("SKU_EXISTS");
        (await Json(await c.GetAsync("/api/v1/admin/items"))).GetProperty("items").GetArrayLength().Should().Be(1);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
        (await db.Set<CatalogItemAuditEntry>().CountAsync()).Should().Be(1);
    }

    // ---- AC-016 -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Put_WhenRetiringItemWithNoPublishedPackages_ShouldRetire()
    {
        using var app = NewApp();
        var c = await Central(app);
        var id = await Create(c);

        var res = await c.PutAsJsonAsync($"/api/v1/admin/items/{id}", Body(active: false));

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Json(res)).GetProperty("active").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Put_WhenRetiringItemUsedByPublishedPackage_ShouldReturn409ItemInUseListingPackages()
    {
        using var app = NewApp();
        var pkg = Guid.NewGuid();
        var c = await Central(app);
        // US-008 is not built yet, so the package-usage port is replaced by a stub that reports one published package.
        using var stubbed = app.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            var old = s.Single(d => d.ServiceType == typeof(Spark.Application.Catalog.ICatalogItemRepository));
            s.Remove(old);
            s.AddScoped<Spark.Application.Catalog.ICatalogItemRepository>(sp =>
                new UsageStub(ActivatorUtilities.CreateInstance<Spark.Infrastructure.Catalog.CatalogItemRepository>(sp), pkg));
        }));
        Seed(stubbed, StaffRole.CentralAdmin, "central2@spark.example");
        var c2 = await SignedIn(stubbed, "central2@spark.example");
        var id = await Create(c2, "LIGHTS-1", "Lights");

        var res = await c2.PutAsJsonAsync($"/api/v1/admin/items/{id}", Body("LIGHTS-1", "Lights", active: false));

        res.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var body = await Json(res);
        body.GetProperty("code").GetString().Should().Be("ITEM_IN_USE");
        body.GetProperty("packages")[0].GetProperty("id").GetGuid().Should().Be(pkg);
        (await Json(await c2.GetAsync($"/api/v1/admin/items/{id}"))).GetProperty("active").GetBoolean().Should().BeTrue();
        c.Dispose();
    }

    private sealed class UsageStub(Spark.Infrastructure.Catalog.CatalogItemRepository inner, Guid pkg) : Spark.Application.Catalog.ICatalogItemRepository
    {
        public Task<IReadOnlyList<CatalogItem>> ListAsync(CancellationToken ct = default) => inner.ListAsync(ct);
        public Task<CatalogItem?> FindAsync(Guid id, CancellationToken ct = default) => inner.FindAsync(id, ct);
        public Task<bool> SkuExistsAsync(string s, Guid? e, CancellationToken ct = default) => inner.SkuExistsAsync(s, e, ct);
        public Task AddAsync(CatalogItem i, CatalogItemVersion v, CatalogItemAuditEntry a, CancellationToken ct = default) => inner.AddAsync(i, v, a, ct);
        public Task SaveAsync(CatalogItem i, CatalogItemVersion v, CatalogItemAuditEntry a, CancellationToken ct = default) => inner.SaveAsync(i, v, a, ct);
        public Task<IReadOnlyList<Spark.Application.Catalog.PackageRef>> PublishedPackagesUsingAsync(Guid itemId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Spark.Application.Catalog.PackageRef>>([new(pkg, "Classic Holiday")]);
    }

    // ---- authorization ------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("GET")]
    [InlineData("POST")]
    public async Task AdminItems_WhenNoToken_ShouldReturn401(string method)
    {
        using var app = NewApp();
        var res = await app.CreateClient().SendAsync(new HttpRequestMessage(new HttpMethod(method), "/api/v1/admin/items"));
        res.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task AdminItems_WhenCustomerToken_ShouldReturn403()
    {
        using var app = NewApp();
        var central = await Central(app);
        await Create(central);
        var c = app.CreateClient();
        var email = $"cust-{Guid.NewGuid():N}@example.com";
        await c.PostAsJsonAsync("/api/v1/auth/register", new { email, password = Password, name = "Jordan" });
        var s = await c.PostAsJsonAsync("/api/v1/auth/signin", new { email, password = Password });
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await Json(s)).GetProperty("accessToken").GetString());

        var res = await c.GetAsync("/api/v1/admin/items");

        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await res.Content.ReadAsStringAsync()).Should().NotContain("WREATH");
    }

    [Theory]
    [InlineData(StaffRole.LocationAdmin)]
    [InlineData(StaffRole.LocationCrewManager)]
    public async Task AdminItems_WhenLocationStaff_ShouldReturn403ForReadAndWrite(StaffRole role)
    {
        using var app = NewApp();
        var central = await Central(app);
        var id = await Create(central);
        Seed(app, role, "loc@spark.example", Guid.NewGuid());
        var c = await SignedIn(app, "loc@spark.example");

        (await c.GetAsync("/api/v1/admin/items")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await c.PostAsJsonAsync("/api/v1/admin/items", Body("HACK-1"))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await c.PutAsJsonAsync($"/api/v1/admin/items/{id}", Body(active: false))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Json(await central.GetAsync("/api/v1/admin/items"))).GetProperty("items")[0].GetProperty("active").GetBoolean().Should().BeTrue();
    }
}
