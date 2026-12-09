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

namespace Spark.Api.Tests.Cart;

public class CartApiTests
{
    private const string Password = "Correct-Horse-9";
    private const string CartUrl = "/api/v1/me/cart";
    private const string LinesUrl = "/api/v1/me/cart/lines";

    private sealed record World(Guid PackageId, Guid SpringPackageId, Guid Signature, Guid Living);

    private static SparkApiFactory NewApp() => new("InMemory", "cart-" + Guid.NewGuid());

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

    private static async Task<Guid> AddHome(HttpClient c, string nickname)
    {
        var res = await c.PostAsJsonAsync("/api/v1/me/homes", new
        {
            nickname, street = "412 Maple St", city = "Plano", state = "TX", zip = "75074", country = "US", homeType = "single-family", sizeSqFt = 2400,
        });
        res.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await Json(res)).GetProperty("id").GetGuid();
    }

    private static Package NewPackage(string name, string collection, Season season, Guid tier, Guid living)
    {
        var p = Package.Create(name, collection, 3, 5, season.Id, "Cozy", "https://cdn.example.com/p.jpg", "Porch");
        p.ReplacePart(PackagePartKind.Interior, [new(living, false, null, []), new(Guid.NewGuid(), false, null, []), new(Guid.NewGuid(), false, null, [])]);
        p.ReplacePart(PackagePartKind.Exterior, [new(Guid.NewGuid(), false, null, [])]);
        var past = DateTimeOffset.UtcNow.AddDays(-1);
        p.SetPrices([new(PackagePartKind.Interior, tier, 56000, 13000, past), new(PackagePartKind.Exterior, tier, 43000, null, past)], past);
        p.Publish();
        return p;
    }

    private static World Seed(SparkApiFactory app)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var fall = Season.Create("Fall", 2026, today.AddDays(-10), today.AddDays(30), today.AddDays(31), today.AddDays(60));
        var spring = Season.Create("Spring", 2027, today.AddDays(-10), today.AddDays(30), today.AddDays(31), today.AddDays(60));
        var signature = Tier.Create("SIGNATURE", "Signature", null, null);
        var living = Guid.NewGuid();
        var p = NewPackage("Fall Cozy Home", "Fall", fall, signature.Id, living);
        var sp = NewPackage("Spring Blossom", "Spring", spring, signature.Id, living);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
        db.Set<Season>().AddRange(fall, spring);
        db.Set<Tier>().Add(signature);
        db.Set<Package>().AddRange(p, sp);
        db.SaveChanges();
        return new World(p.Id, sp.Id, signature.Id, living);
    }

    private static object Body(World w, Guid? package = null, Guid? home = null, string? recipient = null, string scope = "BOTH") => new
    {
        packageId = package ?? w.PackageId, scope, tierId = w.Signature, rooms = 3, roomTypes = new[] { w.Living, w.Living, w.Living },
        areas = Array.Empty<Guid>(), addOns = Array.Empty<object>(), homeId = home, recipientName = recipient,
    };

    private static IEnumerable<JsonElement> AllLines(JsonElement cart) => cart.GetProperty("groups").EnumerateArray().SelectMany(g => g.GetProperty("lines").EnumerateArray());

    [Fact]
    public async Task Cart_WhenSignedOut_ShouldReturn401()
    {
        using var app = NewApp();
        var c = app.CreateClient();

        (await c.GetAsync(CartUrl)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await c.PostAsJsonAsync(LinesUrl, new { })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await c.DeleteAsync($"{LinesUrl}/{Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Get_WhenNothingAdded_ShouldReturnEmptyCart()
    {
        using var app = NewApp();
        var c = await Customer(app);

        var res = await c.GetAsync(CartUrl);

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var j = await Json(res);
        j.GetProperty("groups").GetArrayLength().Should().Be(0);
        j.GetProperty("totalDue").GetProperty("minor").GetInt64().Should().Be(0);
    }

    [Fact]
    public async Task Post_WhenDifferentHomesSeasonsAndRecipients_ShouldKeepAllInOneCartAndGroupBoth()
    {
        using var app = NewApp();
        var w = Seed(app);
        var c = await Customer(app);
        var maple = await AddHome(c, "Maple Lane");
        var lake = await AddHome(c, "Lake House");

        (await c.PostAsJsonAsync(LinesUrl, Body(w, home: maple))).StatusCode.Should().Be(HttpStatusCode.Created);
        (await c.PostAsJsonAsync(LinesUrl, Body(w, w.SpringPackageId, home: lake))).StatusCode.Should().Be(HttpStatusCode.Created);
        var res = await c.PostAsJsonAsync(LinesUrl, Body(w, w.SpringPackageId, recipient: "Jordan Lee"));

        res.StatusCode.Should().Be(HttpStatusCode.Created, await res.Content.ReadAsStringAsync());
        var cart = await Json(res);
        AllLines(cart).Should().HaveCount(3);
        cart.GetProperty("subtotal").GetProperty("minor").GetInt64().Should().Be(3 * 99000);

        var byHome = await Json(await c.GetAsync(CartUrl + "?groupBy=home"));
        byHome.GetProperty("groups").EnumerateArray().Select(g => g.GetProperty("label").GetString())
            .Should().BeEquivalentTo(["For: Maple Lane", "For: Lake House", "Gift for: Jordan Lee"]);
        byHome.GetProperty("groups")[0].GetProperty("subtotal").GetProperty("minor").GetInt64().Should().Be(99000);

        var byRecipient = await Json(await c.GetAsync(CartUrl + "?groupBy=recipient"));
        byRecipient.GetProperty("groups").EnumerateArray().Select(g => (g.GetProperty("label").GetString(), g.GetProperty("subtotal").GetProperty("minor").GetInt64()))
            .Should().BeEquivalentTo([("For: me", 198000L), ("Gift for: Jordan Lee", 99000L)]);
    }

    [Fact]
    public async Task Get_ShouldReturnTheConfigurationOfEachLine()
    {
        using var app = NewApp();
        var w = Seed(app);
        var c = await Customer(app);
        var maple = await AddHome(c, "Maple Lane");
        await c.PostAsJsonAsync(LinesUrl, Body(w, home: maple));

        var line = AllLines(await Json(await c.GetAsync(CartUrl))).Single();

        line.GetProperty("packageName").GetString().Should().Be("Fall Cozy Home");
        line.GetProperty("season").GetString().Should().Be("Fall");
        line.GetProperty("year").GetInt32().Should().Be(2026);
        line.GetProperty("parts").EnumerateArray().Select(p => p.GetString()).Should().Equal("INTERIOR", "EXTERIOR");
        line.GetProperty("tier").GetString().Should().Be("SIGNATURE");
        line.GetProperty("rooms").GetInt32().Should().Be(3);
        line.GetProperty("roomTypes").GetArrayLength().Should().Be(3);
        line.GetProperty("price").GetProperty("minor").GetInt64().Should().Be(99000);
        line.GetProperty("available").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task Put_And_Delete_ShouldUpdateTotalsImmediately()
    {
        using var app = NewApp();
        var w = Seed(app);
        var c = await Customer(app);
        var maple = await AddHome(c, "Maple Lane");
        var added = await Json(await c.PostAsJsonAsync(LinesUrl, Body(w, home: maple)));
        var id = added.GetProperty("lineId").GetGuid();

        var edited = await c.PutAsJsonAsync($"{LinesUrl}/{id}", Body(w, home: maple, scope: "INTERIOR"));

        edited.StatusCode.Should().Be(HttpStatusCode.OK, await edited.Content.ReadAsStringAsync());
        (await Json(edited)).GetProperty("totalDue").GetProperty("minor").GetInt64().Should().Be(56000);

        var removed = await c.DeleteAsync($"{LinesUrl}/{id}");
        removed.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Json(removed)).GetProperty("totalDue").GetProperty("minor").GetInt64().Should().Be(0);
    }

    [Fact]
    public async Task Post_WhenInvalid_ShouldReturn400_404_Or_422()
    {
        using var app = NewApp();
        var w = Seed(app);
        var c = await Customer(app);
        var maple = await AddHome(c, "Maple Lane");

        var noOwner = await c.PostAsJsonAsync(LinesUrl, Body(w));
        noOwner.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Json(noOwner)).GetProperty("errors").TryGetProperty("homeId", out _).Should().BeTrue();

        (await c.PostAsJsonAsync(LinesUrl, Body(w, home: Guid.NewGuid()))).StatusCode.Should().Be(HttpStatusCode.NotFound);

        var noPart = await c.PostAsJsonAsync(LinesUrl, Body(w, home: maple, scope: "NONE"));
        noPart.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await Json(noPart)).GetProperty("code").GetString().Should().Be("PART_REQUIRED");

        (await c.GetAsync(CartUrl + "?groupBy=color")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await c.PutAsJsonAsync($"{LinesUrl}/{Guid.NewGuid()}", Body(w, home: maple))).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Get_WhenPackageRetiredAfterAdd_ShouldFlagLineUnavailableAndExcludeItFromTotal()
    {
        using var app = NewApp();
        var w = Seed(app);
        var c = await Customer(app);
        var maple = await AddHome(c, "Maple Lane");
        await c.PostAsJsonAsync(LinesUrl, Body(w, home: maple));
        await c.PostAsJsonAsync(LinesUrl, Body(w, w.SpringPackageId, home: maple));
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
            db.Set<Package>().Single(p => p.Id == w.SpringPackageId).Retire();
            db.SaveChanges();
        }

        var cart = await Json(await c.GetAsync(CartUrl));

        var gone = AllLines(cart).Single(l => l.GetProperty("packageName").GetString() == "Spring Blossom");
        gone.GetProperty("available").GetBoolean().Should().BeFalse();
        gone.GetProperty("unavailable").GetProperty("replacementHint").GetString().Should().Contain("Remove");
        cart.GetProperty("unavailableCount").GetInt32().Should().Be(1);
        cart.GetProperty("totalDue").GetProperty("minor").GetInt64().Should().Be(99000);
    }

    [Fact]
    public async Task Cart_ShouldBeIsolatedPerCustomer()
    {
        using var app = NewApp();
        var w = Seed(app);
        var a = await Customer(app);
        var b = await Customer(app);
        var home = await AddHome(a, "Maple Lane");
        var added = await Json(await a.PostAsJsonAsync(LinesUrl, Body(w, home: home)));

        AllLines(await Json(await b.GetAsync(CartUrl))).Should().BeEmpty();
        (await b.DeleteAsync($"{LinesUrl}/{added.GetProperty("lineId").GetGuid()}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
