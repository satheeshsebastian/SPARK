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

namespace Spark.Api.Tests.Pricing;

public class QuoteCalculatorApiTests
{
    private const string Password = "Correct-Horse-9";
    private const string Url = "/api/v1/pricing/quote";

    private sealed record World(Guid PackageId, Guid Essential, Guid Signature, Guid Living, Guid Dining, Guid Bedroom, Guid Entry, Guid Yard, Guid AddOnId);

    private static SparkApiFactory NewApp() => new("InMemory", "quote-" + Guid.NewGuid());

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
        var essential = Tier.Create("ESSENTIAL", "Essential", null, null);
        var signature = Tier.Create("SIGNATURE", "Signature", null, null);
        var living = Guid.NewGuid();
        var dining = Guid.NewGuid();
        var bedroom = Guid.NewGuid();
        var entry = Guid.NewGuid();
        var yard = Guid.NewGuid();
        var p = Package.Create("Fall Cozy Home", "Fall", 3, 5, season.Id, "Cozy", "https://cdn.example.com/p.jpg", "Porch");
        p.ReplacePart(PackagePartKind.Interior, [new(living, false, null, []), new(dining, false, null, []), new(bedroom, false, null, [])]);
        p.ReplacePart(PackagePartKind.Exterior, [new(entry, false, null, []), new(yard, true, 7000, [])]);
        var past = DateTimeOffset.UtcNow.AddDays(-1);
        p.SetPrices([
            new(PackagePartKind.Interior, essential.Id, 39000, 9500, past), new(PackagePartKind.Exterior, essential.Id, 29000, null, past),
            new(PackagePartKind.Interior, signature.Id, 56000, 13000, past), new(PackagePartKind.Exterior, signature.Id, 43000, null, past)], past);
        p.Publish();
        var item = CatalogItem.Create("WRE-1", "Extra wreath", "Door", "each", null, null, null);
        var addOn = AddOn.Create(item.Id, 4500, 3, [p.Id]);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
        db.Set<Season>().Add(season);
        db.Set<Tier>().AddRange(essential, signature);
        db.Set<Package>().Add(p);
        db.Set<CatalogItem>().Add(item);
        db.Set<AddOn>().Add(addOn);
        db.SaveChanges();
        return new World(p.Id, essential.Id, signature.Id, living, dining, bedroom, entry, yard, addOn.Id);
    }

    private static object Line(World w, string scope = "BOTH", Guid? tier = null, int rooms = 3, Guid[]? areas = null, object[]? addOns = null) => new
    {
        packageId = w.PackageId, scope, tierId = tier ?? w.Signature, rooms,
        roomTypes = Enumerable.Repeat(w.Living, rooms).ToArray(), areas = areas ?? [], addOns = addOns ?? [],
    };

    [Fact]
    public async Task Post_WhenSelectionPriced_ShouldReturnItemizedQuoteInUsd()
    {
        using var app = NewApp();
        var w = Seed(app);
        var c = await Customer(app);

        var res = await c.PostAsJsonAsync(Url, new
        {
            lines = new[] { Line(w, rooms: 4, areas: [w.Yard], addOns: [new { addOnId = w.AddOnId, qty = 2 }]) },
        });

        res.StatusCode.Should().Be(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        var j = await Json(res);
        j.GetProperty("quoteId").GetString().Should().StartWith("q_");
        j.GetProperty("currency").GetString().Should().Be("USD");
        j.GetProperty("configVersion").GetString().Should().StartWith("pv_");
        var line = j.GetProperty("lines")[0];
        line.GetProperty("tier").GetString().Should().Be("SIGNATURE");
        var parts = line.GetProperty("parts");
        parts[0].GetProperty("extraRooms").GetInt32().Should().Be(1);
        parts[0].GetProperty("extraRoomsTotal").GetProperty("minor").GetInt64().Should().Be(13000);
        parts[1].GetProperty("total").GetProperty("minor").GetInt64().Should().Be(50000);
        line.GetProperty("addOns")[0].GetProperty("total").GetProperty("minor").GetInt64().Should().Be(9000);
        line.GetProperty("addOns")[0].GetProperty("name").GetString().Should().Be("Extra wreath");
        line.GetProperty("subtotal").GetProperty("amount").GetDecimal().Should().Be(1280.00m);
        j.GetProperty("totalDue").GetProperty("minor").GetInt64().Should().Be(69000 + 50000 + 9000);
    }

    [Fact]
    public async Task Post_WhenSameSelectionTwice_ShouldReturnSamePrice()
    {
        using var app = NewApp();
        var w = Seed(app);
        var c = await Customer(app);
        var body = new { lines = new[] { Line(w, "INTERIOR", w.Essential) } };

        var a = await Json(await c.PostAsJsonAsync(Url, body));
        var b = await Json(await c.PostAsJsonAsync(Url, body));

        a.GetProperty("totalDue").GetProperty("minor").GetInt64().Should().Be(39000);
        b.GetProperty("totalDue").GetProperty("minor").GetInt64().Should().Be(39000);
        b.GetProperty("configVersion").GetString().Should().Be(a.GetProperty("configVersion").GetString());
    }

    [Fact]
    public async Task Post_WhenAddOnAboveMax_ShouldReturn422()
    {
        using var app = NewApp();
        var w = Seed(app);
        var c = await Customer(app);

        var res = await c.PostAsJsonAsync(Url, new { lines = new[] { Line(w, addOns: [new { addOnId = w.AddOnId, qty = 4 }]) } });

        res.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await Json(res)).GetProperty("code").GetString().Should().Be("ADDON_ABOVE_MAX");
    }

    [Fact]
    public async Task Post_WhenAddOnUnknown_ShouldReturn422AddOnNotAllowed()
    {
        using var app = NewApp();
        var w = Seed(app);
        var c = await Customer(app);

        var res = await c.PostAsJsonAsync(Url, new { lines = new[] { Line(w, addOns: [new { addOnId = Guid.NewGuid(), qty = 1 }]) } });

        res.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await Json(res)).GetProperty("code").GetString().Should().Be("ADDON_NOT_ALLOWED");
    }

    [Theory]
    [InlineData("", "PART_REQUIRED", 3)]
    [InlineData("INTERIOR", "ROOMS_BELOW_DEFAULT", 2)]
    [InlineData("INTERIOR", "ROOMS_ABOVE_MAX", 6)]
    public async Task Post_WhenRulesBroken_ShouldReturn422WithContractCode(string scope, string code, int rooms)
    {
        using var app = NewApp();
        var w = Seed(app);
        var c = await Customer(app);

        var res = await c.PostAsJsonAsync(Url, new { lines = new[] { Line(w, scope, rooms: rooms) } });

        res.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await Json(res)).GetProperty("code").GetString().Should().Be(code);
    }

    [Fact]
    public async Task Post_WhenPackageUnknownOrBodyInvalid_ShouldReturn422Or400()
    {
        using var app = NewApp();
        var w = Seed(app);
        var c = await Customer(app);

        var unknown = await c.PostAsJsonAsync(Url, new { lines = new[] { new { packageId = Guid.NewGuid(), scope = "BOTH", rooms = 3 } } });
        unknown.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await Json(unknown)).GetProperty("code").GetString().Should().Be("PACKAGE_NOT_AVAILABLE");

        var empty = await c.PostAsJsonAsync(Url, new { lines = Array.Empty<object>() });
        empty.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Json(empty)).GetProperty("errors").TryGetProperty("lines", out _).Should().BeTrue();

        var badRooms = await c.PostAsJsonAsync(Url, new { lines = new[] { new { packageId = w.PackageId, scope = "INTERIOR", rooms = 3, roomTypes = new[] { w.Living } } } });
        badRooms.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Json(badRooms)).GetProperty("errors").TryGetProperty("lines[0].roomTypes", out _).Should().BeTrue();
    }

    [Fact]
    public async Task Get_ShouldReturnOwnQuoteOnlyAndNotFoundForOthers()
    {
        using var app = NewApp();
        var w = Seed(app);
        var owner = await Customer(app);
        var id = (await Json(await owner.PostAsJsonAsync(Url, new { lines = new[] { Line(w) } }))).GetProperty("quoteId").GetString();

        var mine = await owner.GetAsync($"{Url}/{id}");
        var other = await (await Customer(app)).GetAsync($"{Url}/{id}");

        mine.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Json(mine)).GetProperty("totalDue").GetProperty("minor").GetInt64().Should().Be(99000);
        other.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await owner.GetAsync($"{Url}/q_unknown")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Endpoints_WhenNotSignedIn_ShouldReturn401()
    {
        using var app = NewApp();
        var anon = app.CreateClient();

        (await anon.PostAsJsonAsync(Url, new { lines = Array.Empty<object>() })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await anon.GetAsync($"{Url}/q_1")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
