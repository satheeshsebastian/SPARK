using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Spark.Api.Tests.Health;
using Spark.Domain.AdminCatalog;
using Spark.Domain.Catalog;
using Spark.Domain.Packages;
using Spark.Infrastructure.Persistence;

namespace Spark.Api.Tests.Plans;

public class PackageSelectionApiTests
{
    private const string Password = "Correct-Horse-9";

    private sealed record World(Guid PackageId, Guid Signature, Guid Living, Guid Dining, Guid Bedroom, Guid Entry, Guid Porch, Guid Yard);

    private static SparkApiFactory NewApp() => new("InMemory", "pkgsel-" + Guid.NewGuid());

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

    private static World Seed(SparkApiFactory app)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var season = Season.Create("Fall", 2026, today.AddDays(-10), today.AddDays(30), today.AddDays(31), today.AddDays(60));
        var signature = Tier.Create("SIGNATURE", "Signature", null, null);
        var w = new World(Guid.Empty, signature.Id, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var p = Package.Create("Fall Cozy Home", "Fall", 3, 5, season.Id, "Cozy", "https://cdn.example.com/p.jpg", "Porch");
        p.ReplacePart(PackagePartKind.Interior, [new(w.Living, false, null, []), new(w.Dining, false, null, []), new(w.Bedroom, false, null, [])]);
        p.ReplacePart(PackagePartKind.Exterior, [new(w.Entry, false, null, []), new(w.Porch, false, null, []), new(w.Yard, true, 7000, [])]);
        var past = DateTimeOffset.UtcNow.AddDays(-1);
        p.SetPrices([new(PackagePartKind.Interior, signature.Id, 56000, 13000, past), new(PackagePartKind.Exterior, signature.Id, 43000, null, past)], past);
        p.Publish();
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
        db.Set<Season>().Add(season);
        if (!db.Set<Tier>().Any(t => t.Code == "SIGNATURE")) db.Set<Tier>().Add(signature);
        else signature = db.Set<Tier>().First(t => t.Code == "SIGNATURE");
        db.Set<Package>().Add(p);
        db.SaveChanges();
        return w with { PackageId = p.Id, Signature = signature.Id };
    }

    /// <summary>Creates a plan line for the signed-in customer; returns (planId, lineId).</summary>
    private static async Task<(Guid Plan, Guid Line)> Line(HttpClient c, World w)
    {
        var home = await c.PostAsJsonAsync("/api/v1/me/homes", new
        {
            nickname = "Home", street = "412 Maple St", city = "Plano", state = "TX", zip = "75074", country = "US", homeType = "single-family", sizeSqFt = 2400,
        });
        var homeId = (await Json(home)).GetProperty("id").GetGuid();
        var plan = Guid.NewGuid();
        var res = await c.PostAsJsonAsync($"/api/v1/me/plans/{plan}/lines", new
        {
            homeId, selections = new[] { new { season = "Fall", year = 2026, packageId = w.PackageId } },
        });
        res.StatusCode.Should().Be(HttpStatusCode.Created, await res.Content.ReadAsStringAsync());
        return (plan, (await Json(res)).GetProperty("lines")[0].GetProperty("id").GetGuid());
    }

    private static string Url(Guid plan, Guid line) => $"/api/v1/me/plans/{plan}/lines/{line}/configuration";

    [Fact]
    public async Task Put_WhenBothWithExtraRoomAndOptionalArea_ShouldStoreAndReturnBreakdown()
    {
        using var app = NewApp();
        var w = Seed(app);
        var c = await Customer(app);
        var (plan, line) = await Line(c, w);

        var res = await c.PutAsJsonAsync(Url(plan, line), new
        {
            scope = "BOTH", tierId = w.Signature, rooms = 4, roomTypeIds = new[] { w.Living, w.Dining, w.Bedroom, w.Bedroom }, areaIds = new[] { w.Yard },
        });

        res.StatusCode.Should().Be(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        var j = await Json(res);
        j.GetProperty("configuration").GetProperty("areaIds").GetArrayLength().Should().Be(3);
        var interior = j.GetProperty("breakdown").GetProperty("interior");
        interior.GetProperty("extraRooms").GetInt32().Should().Be(1);
        interior.GetProperty("includedRooms").GetInt32().Should().Be(3);
        interior.GetProperty("total").GetInt64().Should().Be(69000);
        j.GetProperty("breakdown").GetProperty("subtotal").GetInt64().Should().Be(69000 + 50000);

        var get = await Json(await c.GetAsync(Url(plan, line)));
        get.GetProperty("configuration").GetProperty("scope").GetString().Should().Be("BOTH");
        get.GetProperty("configuration").GetProperty("rooms").GetInt32().Should().Be(4);
    }

    [Fact]
    public async Task Get_WhenNotConfigured_ShouldReturnNullConfiguration()
    {
        using var app = NewApp();
        var w = Seed(app);
        var c = await Customer(app);
        var (plan, line) = await Line(c, w);

        var j = await Json(await c.GetAsync(Url(plan, line)));

        j.GetProperty("configuration").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Theory]
    [InlineData("", "PART_REQUIRED", 3)]
    [InlineData("INTERIOR", "ROOMS_BELOW_DEFAULT", 2)]
    [InlineData("INTERIOR", "ROOMS_ABOVE_MAX", 6)]
    public async Task Put_WhenRulesBroken_ShouldReturn422WithContractCode(string scope, string code, int rooms)
    {
        using var app = NewApp();
        var w = Seed(app);
        var c = await Customer(app);
        var (plan, line) = await Line(c, w);

        var res = await c.PutAsJsonAsync(Url(plan, line), new { scope, rooms, roomTypeIds = Enumerable.Repeat(w.Living, rooms).ToArray() });

        res.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await Json(res)).GetProperty("code").GetString().Should().Be(code);
    }

    [Fact]
    public async Task Put_WhenRoomTypeMissing_ShouldReturn400WithFieldError()
    {
        using var app = NewApp();
        var w = Seed(app);
        var c = await Customer(app);
        var (plan, line) = await Line(c, w);

        var res = await c.PutAsJsonAsync(Url(plan, line), new { scope = "INTERIOR", rooms = 3, roomTypeIds = new[] { w.Living } });

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Json(res)).GetProperty("errors").TryGetProperty("roomTypeIds", out _).Should().BeTrue();
    }

    [Fact]
    public async Task Endpoints_WhenNotSignedIn_ShouldReturn401()
    {
        using var app = NewApp();
        var anon = app.CreateClient();
        var url = Url(Guid.NewGuid(), Guid.NewGuid());

        (await anon.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await anon.PutAsJsonAsync(url, new { scope = "BOTH" })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Endpoints_WhenLineBelongsToAnotherCustomer_ShouldReturn404()
    {
        using var app = NewApp();
        var w = Seed(app);
        var owner = await Customer(app);
        var (plan, line) = await Line(owner, w);
        var other = await Customer(app);

        (await other.GetAsync(Url(plan, line))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await other.PutAsJsonAsync(Url(plan, line), new { scope = "EXTERIOR" })).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
