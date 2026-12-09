using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Spark.Api.Tests.Health;
using Spark.Domain.AdminCatalog;
using Spark.Domain.Assistant;
using Spark.Domain.Catalog;
using Spark.Domain.Packages;
using Spark.Infrastructure.Persistence;

namespace Spark.Api.Tests.Assistant;

public class AssistantChatApiTests
{
    private const string Password = "Correct-Horse-9";
    private const string SessionsUrl = "/api/v1/assistant/sessions";
    private const string QuoteUrl = "/api/v1/pricing/quote";
    private const string CartUrl = "/api/v1/me/cart";

    private sealed record World(Guid PackageId, Guid Signature, Guid Living);

    private static SparkApiFactory NewApp() => new("InMemory", "assistant-" + Guid.NewGuid());

    private static async Task<JsonElement> Json(HttpResponseMessage r) => JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;

    private static async Task<HttpClient> Customer(SparkApiFactory f, bool withHome = true)
    {
        var c = f.CreateClient();
        var email = $"api-{Guid.NewGuid():N}@example.com";
        (await c.PostAsJsonAsync("/api/v1/auth/register", new { email, password = Password, name = "Jordan Rivera" })).StatusCode.Should().Be(HttpStatusCode.Accepted);
        var res = await c.PostAsJsonAsync("/api/v1/auth/signin", new { email, password = Password });
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await Json(res)).GetProperty("refreshToken").GetString());
        if (withHome)
        {
            var home = await c.PostAsJsonAsync("/api/v1/me/homes", new
            {
                nickname = "Maple Lane", street = "412 Maple St", city = "Plano", state = "TX", zip = "75074", country = "US", homeType = "single-family", sizeSqFt = 2400,
            });
            home.StatusCode.Should().Be(HttpStatusCode.Created);
        }
        return c;
    }

    private static World Seed(SparkApiFactory app)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var fall = Season.Create("Fall", 2026, today.AddDays(-10), today.AddDays(30), today.AddDays(31), today.AddDays(60));
        var signature = Tier.Create("SIGNATURE", "Signature", null, null);
        var living = Guid.NewGuid();
        var p = Package.Create("Fall Cozy Home", "Fall", 3, 5, fall.Id, "Cozy", "https://cdn.example.com/p.jpg", "Porch");
        p.ReplacePart(PackagePartKind.Interior, [new(living, false, null, []), new(Guid.NewGuid(), false, null, []), new(Guid.NewGuid(), false, null, [])]);
        p.ReplacePart(PackagePartKind.Exterior, [new(Guid.NewGuid(), false, null, [])]);
        var past = DateTimeOffset.UtcNow.AddDays(-1);
        p.SetPrices([new(PackagePartKind.Interior, signature.Id, 56000, 13000, past), new(PackagePartKind.Exterior, signature.Id, 43000, null, past)], past);
        p.Publish();
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
        db.Set<Season>().Add(fall);
        db.Set<Tier>().Add(signature);
        db.Set<Package>().Add(p);
        db.SaveChanges();
        return new World(p.Id, signature.Id, living);
    }

    private static async Task<Guid> Open(HttpClient c)
    {
        var res = await c.PostAsync(SessionsUrl, null);
        res.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await Json(res)).GetProperty("sessionId").GetGuid();
    }

    private static Task<HttpResponseMessage> Say(HttpClient c, Guid session, string text) =>
        c.PostAsJsonAsync($"{SessionsUrl}/{session}/messages", new { text });

    private static IEnumerable<JsonElement> Lines(JsonElement cart) =>
        cart.GetProperty("groups").EnumerateArray().SelectMany(g => g.GetProperty("lines").EnumerateArray());

    private static async Task<long> ConfiguratorPrice(HttpClient c, World w, int rooms)
    {
        var res = await c.PostAsJsonAsync(QuoteUrl, new
        {
            lines = new[] { new { packageId = w.PackageId, scope = "BOTH", tierId = w.Signature, rooms, roomTypes = Enumerable.Repeat(w.Living, rooms).ToArray(), areas = Array.Empty<Guid>(), addOns = Array.Empty<object>() } },
        });
        res.StatusCode.Should().Be(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        return (await Json(res)).GetProperty("lines")[0].GetProperty("subtotal").GetProperty("minor").GetInt64();
    }

    [Fact]
    public async Task Assistant_WhenSignedOut_ShouldReturn401()
    {
        using var app = NewApp();
        var c = app.CreateClient();

        (await c.PostAsync(SessionsUrl, null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await Say(c, Guid.NewGuid(), "hi")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Message_WhenTextMissingOrSessionUnknown_ShouldReturn400Or404()
    {
        using var app = NewApp();
        var c = await Customer(app);
        var session = await Open(c);

        (await Say(c, session, "  ")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Say(c, Guid.NewGuid(), "hello")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Say(c, session, new string('x', 1001))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Message_WhenSessionBelongsToAnotherCustomer_ShouldReturn404()
    {
        using var app = NewApp();
        var owner = await Customer(app);
        var other = await Customer(app);
        var session = await Open(owner);

        (await Say(other, session, "hello")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // AC-080, AC-081, AC-082
    [Fact]
    public async Task Message_WhenCustomerDescribesWants_ShouldRecommendTheLivePackageAtTheConfiguratorPriceWithoutTouchingTheCart()
    {
        using var app = NewApp();
        var w = Seed(app);
        var c = await Customer(app);
        var session = await Open(c);

        var res = await Say(c, session, "Fall, 3 bedrooms, front porch, around $1,000.");

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var j = await Json(res);
        j.GetProperty("cartChanged").GetBoolean().Should().BeFalse();
        var s = j.GetProperty("suggestion");
        s.GetProperty("packageId").GetGuid().Should().Be(w.PackageId);
        s.GetProperty("scope").GetString().Should().Be("BOTH");
        s.GetProperty("rooms").GetInt32().Should().Be(3);
        s.GetProperty("price").GetProperty("minor").GetInt64().Should().Be(99000).And.Be(await ConfiguratorPrice(c, w, 3));
        s.GetProperty("includes").GetArrayLength().Should().Be(2);
        j.GetProperty("text").GetString().Should().Contain("Fall Cozy Home").And.Contain("$990").And.Contain("add it to your cart");
        (await Json(await c.GetAsync(CartUrl))).GetProperty("lineCount").GetInt32().Should().Be(0);
    }

    // AC-081
    [Fact]
    public async Task Message_WhenCustomerSaysAddIt_ShouldPutTheSuggestionInTheCartWithTheSamePrice()
    {
        using var app = NewApp();
        var w = Seed(app);
        var c = await Customer(app);
        var session = await Open(c);
        await Say(c, session, "Fall, 3 bedrooms, front porch, around $1,000.");

        var res = await Say(c, session, "Yes, add it to my cart");

        var j = await Json(res);
        j.GetProperty("cartChanged").GetBoolean().Should().BeTrue();
        j.GetProperty("checkoutPath").GetString().Should().Be("/checkout");
        var cart = await Json(await c.GetAsync(CartUrl));
        var line = Lines(cart).Should().ContainSingle().Subject;
        line.GetProperty("id").GetGuid().Should().Be(j.GetProperty("lineId").GetGuid());
        line.GetProperty("packageId").GetGuid().Should().Be(w.PackageId);
        line.GetProperty("homeLabel").GetString().Should().Be("Maple Lane");
        line.GetProperty("price").GetProperty("minor").GetInt64().Should().Be(await ConfiguratorPrice(c, w, 3));
    }

    // AC-081, AC-082
    [Fact]
    public async Task Message_WhenCustomerChangesRoomsAfterAdding_ShouldEditThatLineAtTheConfiguratorPrice()
    {
        using var app = NewApp();
        var w = Seed(app);
        var c = await Customer(app);
        var session = await Open(c);
        await Say(c, session, "Fall, 3 bedrooms, front porch, around $1,000.");
        await Say(c, session, "add it to my cart");

        var res = await Say(c, session, "Change it to 4 rooms");

        (await Json(res)).GetProperty("cartChanged").GetBoolean().Should().BeTrue();
        var line = Lines(await Json(await c.GetAsync(CartUrl))).Should().ContainSingle().Subject;
        line.GetProperty("rooms").GetInt32().Should().Be(4);
        line.GetProperty("price").GetProperty("minor").GetInt64().Should().Be(112000).And.Be(await ConfiguratorPrice(c, w, 4));
    }

    // AC-082
    [Fact]
    public async Task Message_WhenRoomsAreBeyondThePackageMaximum_ShouldRefuseAndKeepTheCartLine()
    {
        using var app = NewApp();
        Seed(app);
        var c = await Customer(app);
        var session = await Open(c);
        await Say(c, session, "Fall, 3 bedrooms, front porch, around $1,000.");
        await Say(c, session, "add it to my cart");

        var res = await Say(c, session, "make it 9 rooms");

        var j = await Json(res);
        j.GetProperty("cartChanged").GetBoolean().Should().BeFalse();
        Lines(await Json(await c.GetAsync(CartUrl))).Should().ContainSingle().Which.GetProperty("rooms").GetInt32().Should().Be(3);
    }

    // AC-081
    [Fact]
    public async Task Message_WhenAddItWithoutASuggestion_ShouldNotChangeTheCart()
    {
        using var app = NewApp();
        Seed(app);
        var c = await Customer(app);
        var session = await Open(c);

        var j = await Json(await Say(c, session, "add it to my cart"));

        j.GetProperty("cartChanged").GetBoolean().Should().BeFalse();
        (await Json(await c.GetAsync(CartUrl))).GetProperty("lineCount").GetInt32().Should().Be(0);
    }

    [Fact]
    public async Task Message_WhenCustomerHasNoHome_ShouldAskForOneAndNotAdd()
    {
        using var app = NewApp();
        Seed(app);
        var c = await Customer(app, withHome: false);
        var session = await Open(c);
        await Say(c, session, "Fall, 3 bedrooms, front porch, around $1,000.");

        var j = await Json(await Say(c, session, "add it to my cart"));

        j.GetProperty("cartChanged").GetBoolean().Should().BeFalse();
        j.GetProperty("text").GetString().Should().Contain("Add a home");
    }

    [Fact]
    public async Task Message_WhenNothingIsPublishedForTheSeason_ShouldNotInventAPackage()
    {
        using var app = NewApp();
        Seed(app);
        var c = await Customer(app);
        var session = await Open(c);

        var j = await Json(await Say(c, session, "Summer please"));

        j.GetProperty("suggestion").ValueKind.Should().Be(JsonValueKind.Null);
        j.GetProperty("text").GetString().Should().Contain("could not find");
    }

    // AC-084
    [Fact]
    public async Task Message_WhenACardNumberIsTyped_ShouldNotStoreItInTheTranscript()
    {
        using var app = NewApp();
        Seed(app);
        var c = await Customer(app);
        var session = await Open(c);

        (await Say(c, session, "Fall please, card 4111 1111 1111 1111")).StatusCode.Should().Be(HttpStatusCode.OK);

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
        var stored = db.Set<AssistantMessage>().Where(m => m.SessionId == session).ToList();
        stored.Should().HaveCount(2).And.OnlyContain(m => !m.Text.Contains("4111"));
    }
}
