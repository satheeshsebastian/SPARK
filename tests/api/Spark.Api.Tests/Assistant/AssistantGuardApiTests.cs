using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Spark.Api.Tests.Health;
using Spark.Application.Assistant;
using Spark.Application.Identity;
using Spark.Domain.AdminCatalog;
using Spark.Domain.Assistant;
using Spark.Domain.Authorization;
using Spark.Domain.Catalog;
using Spark.Domain.Locations;
using Spark.Domain.Packages;
using Spark.Domain.Payments;
using Spark.Infrastructure.Persistence;

namespace Spark.Api.Tests.Assistant;

public class AssistantGuardApiTests
{
    private const string Password = "Correct-Horse-9";
    private const string SessionsUrl = "/api/v1/assistant/sessions";
    private const string QueueUrl = "/api/v1/staff/assistant-handoffs";

    private sealed record World(Location Plano, Location Austin);

    private static SparkApiFactory NewApp() => new("InMemory", "assistant-guard-" + Guid.NewGuid());

    private static async Task<JsonElement> Json(HttpResponseMessage r) => JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;

    private static World Seed(SparkApiFactory app, bool withPackage = true)
    {
        var plano = Location.Create("Dallas-Fort Worth", "America/Chicago", ["75074"], 4);
        var austin = Location.Create("Austin", "America/Chicago", ["78701"], 4);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
        db.Set<Location>().AddRange(plano, austin);
        if (withPackage)
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var fall = Season.Create("Fall", 2026, today.AddDays(-10), today.AddDays(30), today.AddDays(31), today.AddDays(60));
            var signature = Tier.Create("SIGNATURE", "Signature", null, null);
            var p = Package.Create("Fall Cozy Home", "Fall", 3, 5, fall.Id, "Cozy", "https://cdn.example.com/p.jpg", "Porch");
            p.ReplacePart(PackagePartKind.Interior, [new(Guid.NewGuid(), false, null, []), new(Guid.NewGuid(), false, null, []), new(Guid.NewGuid(), false, null, [])]);
            p.ReplacePart(PackagePartKind.Exterior, [new(Guid.NewGuid(), false, null, [])]);
            var past = DateTimeOffset.UtcNow.AddDays(-1);
            p.SetPrices([new(PackagePartKind.Interior, signature.Id, 56000, 13000, past), new(PackagePartKind.Exterior, signature.Id, 43000, null, past)], past);
            p.Publish();
            db.Set<Season>().Add(fall);
            db.Set<Tier>().Add(signature);
            db.Set<Package>().Add(p);
        }
        db.SaveChanges();
        return new World(plano, austin);
    }

    private static async Task<HttpClient> Customer(SparkApiFactory f, string zip = "75074")
    {
        var c = f.CreateClient();
        var email = $"api-{Guid.NewGuid():N}@example.com";
        (await c.PostAsJsonAsync("/api/v1/auth/register", new { email, password = Password, name = "Jordan Rivera" })).StatusCode.Should().Be(HttpStatusCode.Accepted);
        var res = await c.PostAsJsonAsync("/api/v1/auth/signin", new { email, password = Password });
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await Json(res)).GetProperty("refreshToken").GetString());
        var home = await c.PostAsJsonAsync("/api/v1/me/homes", new
        {
            nickname = "Maple Lane", street = "412 Maple St", city = "Plano", state = "TX", zip, country = "US", homeType = "single-family", sizeSqFt = 2400,
        });
        home.StatusCode.Should().Be(HttpStatusCode.Created);
        return c;
    }

    private static HttpClient Staff(SparkApiFactory app, StaffRole role, params Location[] locations)
    {
        var email = $"staff-{Guid.NewGuid():N}@spark.example";
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
            db.Set<StaffUser>().Add(StaffUser.Create(email, "Maria Lopez", hasher.Hash(Password), role, role == StaffRole.CentralAdmin ? [] : locations.Select(l => l.Id).ToList()));
            db.SaveChanges();
        }
        var c = app.CreateClient();
        var res = c.PostAsJsonAsync("/api/v1/staff/auth/signin", new { email, password = Password }).GetAwaiter().GetResult();
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            JsonDocument.Parse(res.Content.ReadAsStringAsync().GetAwaiter().GetResult()).RootElement.GetProperty("accessToken").GetString());
        return c;
    }

    private static async Task<Guid> Open(HttpClient c)
    {
        var res = await c.PostAsync(SessionsUrl, null);
        res.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await Json(res)).GetProperty("sessionId").GetGuid();
    }

    private static Task<HttpResponseMessage> Say(HttpClient c, Guid session, string text) =>
        c.PostAsJsonAsync($"{SessionsUrl}/{session}/messages", new { text });

    // ---- the guard is the model the platform really uses ----

    [Fact]
    public void Model_ShouldResolveToTheGuardedModel()
    {
        using var app = NewApp();
        using var scope = app.Services.CreateScope();

        scope.ServiceProvider.GetRequiredService<IChatModel>().Should().BeOfType<GuardedChatModel>();
    }

    // ---- AC-084 ----

    [Fact]
    public async Task Message_WhenACardNumberIsTyped_ShouldAskNotToShareAndStoreNoCardData()
    {
        using var app = NewApp();
        Seed(app);
        var c = await Customer(app);
        var session = await Open(c);

        var res = await Say(c, session, "Fall please, my card is 4111 1111 1111 1111");

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var j = await Json(res);
        j.GetProperty("text").GetString().Should().Contain("do not share card details").And.NotContain("4111");
        j.GetProperty("suggestion").ValueKind.Should().Be(JsonValueKind.Null);
        using var scope = app.Services.CreateScope();
        var stored = scope.ServiceProvider.GetRequiredService<SparkDbContext>().Set<AssistantMessage>().Where(m => m.SessionId == session).ToList();
        stored.Should().HaveCount(2).And.OnlyContain(m => !m.Text.Contains("4111"));
        stored.Should().Contain(m => m.Text.Contains("[card number removed]"));
    }

    // ---- AC-083 ----

    [Fact]
    public async Task Message_WhenCustomerAsksToBuy_ShouldShowTheFinalCartAndLinkToCheckoutWithoutOrdering()
    {
        using var app = NewApp();
        Seed(app);
        var c = await Customer(app);
        var session = await Open(c);
        await Say(c, session, "Fall, 3 bedrooms, front porch, around $1,000.");
        await Say(c, session, "Yes, add it to my cart");

        var res = await Say(c, session, "Great, I want to buy it now");

        var j = await Json(res);
        j.GetProperty("text").GetString().Should().Contain("final cart").And.Contain("$990").And.Contain("/checkout").And.Contain("cannot place orders");
        j.GetProperty("cartChanged").GetBoolean().Should().BeFalse();
        (await Json(await c.GetAsync("/api/v1/me/cart"))).GetProperty("lineCount").GetInt32().Should().Be(1);
        using var scope = app.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<SparkDbContext>().Set<PaymentSession>().Should().BeEmpty();
    }

    [Fact]
    public async Task CartSummary_ShouldReturnThePendingSuggestionThenTheCartLine_WithTheCheckoutLinkAndNoOrder()
    {
        using var app = NewApp();
        Seed(app);
        var c = await Customer(app);
        var session = await Open(c);
        await Say(c, session, "Fall, 3 bedrooms, front porch, around $1,000.");

        var pending = await Json(await c.GetAsync($"{SessionsUrl}/{session}/cart"));
        pending.GetProperty("suggestion").GetProperty("price").GetProperty("minor").GetInt64().Should().Be(99000);
        pending.GetProperty("inCart").GetBoolean().Should().BeFalse();
        pending.GetProperty("checkoutPath").GetString().Should().Be("/checkout");
        pending.GetProperty("orderPlaced").GetBoolean().Should().BeFalse();

        await Say(c, session, "add it to my cart");
        var inCart = await Json(await c.GetAsync($"{SessionsUrl}/{session}/cart"));
        inCart.GetProperty("inCart").GetBoolean().Should().BeTrue();
        inCart.GetProperty("suggestion").GetProperty("price").GetProperty("minor").GetInt64().Should().Be(99000);
    }

    [Fact]
    public async Task CartSummary_WhenSignedOutOrSessionNotOwned_ShouldReturn401Or404()
    {
        using var app = NewApp();
        Seed(app);
        var owner = await Customer(app);
        var other = await Customer(app);
        var session = await Open(owner);

        (await app.CreateClient().GetAsync($"{SessionsUrl}/{session}/cart")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await other.GetAsync($"{SessionsUrl}/{session}/cart")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ---- AC-085 ----

    [Fact]
    public async Task Handoff_ShouldReachTheQueueOfTheCustomersLocationWithASummary()
    {
        using var app = NewApp();
        var w = Seed(app);
        var c = await Customer(app);
        var session = await Open(c);
        var said = await Json(await Say(c, session, "I need a custom 12-ft entry tree, quote please"));
        said.GetProperty("text").GetString().Should().Contain("Talk to a person");

        var res = await c.PostAsJsonAsync($"{SessionsUrl}/{session}/handoff", new { note = "Evenings are best" });

        res.StatusCode.Should().Be(HttpStatusCode.Created);
        var j = await Json(res);
        var reference = j.GetProperty("reference").GetString()!;
        j.GetProperty("reason").GetString().Should().Be("QUOTE");
        j.GetProperty("locationName").GetString().Should().Be("Dallas-Fort Worth");
        j.GetProperty("message").GetString().Should().Contain("Dallas-Fort Worth").And.Contain(reference);

        var queue = await Json(await Staff(app, StaffRole.LocationAdmin, w.Plano).GetAsync(QueueUrl));
        var item = queue.GetProperty("items").EnumerateArray().Should().ContainSingle().Subject;
        item.GetProperty("reference").GetString().Should().Be(reference);
        item.GetProperty("customer").GetString().Should().Be("Jordan Rivera");
        item.GetProperty("reasonLabel").GetString().Should().Be("Custom quote");
        item.GetProperty("summary").GetString().Should().Contain("custom 12-ft entry tree");
        queue.GetProperty("locationScoped").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task Handoff_ShouldNotBeVisibleToStaffOfAnotherLocation_ButCentralAdminSeesIt()
    {
        using var app = NewApp();
        var w = Seed(app);
        var c = await Customer(app);
        (await c.PostAsJsonAsync("/api/v1/assistant/handoff", new { note = (string?)null })).StatusCode.Should().Be(HttpStatusCode.Created);

        var austin = await Json(await Staff(app, StaffRole.LocationAdmin, w.Austin).GetAsync(QueueUrl));
        var central = await Json(await Staff(app, StaffRole.CentralAdmin).GetAsync(QueueUrl));

        austin.GetProperty("items").GetArrayLength().Should().Be(0);
        central.GetProperty("items").GetArrayLength().Should().Be(1);
        central.GetProperty("scope").GetString().Should().Be("All locations");
    }

    [Fact]
    public async Task Handoff_WhenSessionBelongsToSomeoneElseOrNoteTooLong_ShouldReturn404Or400()
    {
        using var app = NewApp();
        Seed(app);
        var owner = await Customer(app);
        var other = await Customer(app);
        var session = await Open(owner);

        (await other.PostAsJsonAsync($"{SessionsUrl}/{session}/handoff", new { note = "hi" })).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await owner.PostAsJsonAsync($"{SessionsUrl}/{session}/handoff", new { note = new string('x', 501) })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await app.CreateClient().PostAsJsonAsync($"{SessionsUrl}/{session}/handoff", new { note = "x" })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await app.CreateClient().PostAsJsonAsync("/api/v1/assistant/handoff", new { note = "x" })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Handoff_Preview_ShouldShowSummaryAndLocationWithoutQueueing()
    {
        using var app = NewApp();
        var w = Seed(app);
        var c = await Customer(app);
        var session = await Open(c);
        var said = await Say(c, session, "my payment failed twice");
        said.StatusCode.Should().Be(HttpStatusCode.OK, await said.Content.ReadAsStringAsync());

        var res = await c.GetAsync($"/api/v1/assistant/handoff?sessionId={session}");

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var j = await Json(res);
        j.GetProperty("sent").GetBoolean().Should().BeFalse();
        j.GetProperty("reason").GetString().Should().Be("PAYMENT");
        j.GetProperty("locationName").GetString().Should().Be("Dallas-Fort Worth");
        (await Json(await Staff(app, StaffRole.LocationAdmin, w.Plano).GetAsync(QueueUrl))).GetProperty("items").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Queue_ShouldRejectSignedOutCustomersAndOtherLocations()
    {
        using var app = NewApp();
        var w = Seed(app);
        var customer = await Customer(app);

        (await app.CreateClient().GetAsync(QueueUrl)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await customer.GetAsync(QueueUrl)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Staff(app, StaffRole.LocationAdmin, w.Plano).GetAsync($"{QueueUrl}?locationId={w.Austin.Id}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Queue_WhenNothingWaits_ShouldBeEmpty()
    {
        using var app = NewApp();
        var w = Seed(app, withPackage: false);

        var j = await Json(await Staff(app, StaffRole.LocationAdmin, w.Plano).GetAsync(QueueUrl));

        j.GetProperty("items").GetArrayLength().Should().Be(0);
    }
}
