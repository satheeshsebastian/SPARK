using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Spark.Api.Tests.Health;
using Spark.Application.Identity;
using Spark.Domain.AdminCatalog;
using Spark.Domain.Authorization;
using Spark.Domain.Catalog;
using Spark.Domain.Packages;
using Spark.Infrastructure.Persistence;

namespace Spark.Api.Tests.Pricing;

public class DiscountRuleApiTests
{
    private const string Password = "Correct-Horse-9";
    private const string Summary = "/api/v1/pricing/summary";
    private const string Rules = "/api/v1/admin/discount-rules";
    private const string Cap = "/api/v1/admin/discount-cap";

    private static SparkApiFactory NewApp() => new("InMemory", "disc-" + Guid.NewGuid());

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

    private static async Task<HttpClient> Staff(SparkApiFactory app, StaffRole role)
    {
        var email = $"staff-{Guid.NewGuid():N}@spark.example";
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
            db.Set<StaffUser>().Add(StaffUser.Create(email, "Test Staff", hasher.Hash(Password), role, role == StaffRole.CentralAdmin ? [] : [Guid.NewGuid()]));
            db.SaveChanges();
        }
        var c = app.CreateClient();
        var res = await c.PostAsJsonAsync("/api/v1/staff/auth/signin", new { email, password = Password });
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await Json(res)).GetProperty("accessToken").GetString());
        return c;
    }

    private sealed record World(Guid PackageId, Guid Signature, Guid Living);

    private static World Seed(SparkApiFactory app)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var season = Season.Create("Fall", 2026, today.AddDays(-10), today.AddDays(30), today.AddDays(31), today.AddDays(60));
        var signature = Tier.Create("SIGNATURE", "Signature", null, null);
        var living = Guid.NewGuid();
        var entry = Guid.NewGuid();
        var p = Package.Create("Fall Cozy Home", "Fall", 3, 5, season.Id, "Cozy", "https://cdn.example.com/p.jpg", "Porch");
        p.ReplacePart(PackagePartKind.Interior, [new(living, false, null, []), new(Guid.NewGuid(), false, null, []), new(Guid.NewGuid(), false, null, [])]);
        p.ReplacePart(PackagePartKind.Exterior, [new(entry, false, null, [])]);
        var past = DateTimeOffset.UtcNow.AddDays(-1);
        p.SetPrices([new(PackagePartKind.Interior, signature.Id, 56000, 13000, past), new(PackagePartKind.Exterior, signature.Id, 43000, null, past)], past);
        p.Publish();
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
        db.Set<Season>().Add(season);
        db.Set<Tier>().Add(signature);
        db.Set<Package>().Add(p);
        db.SaveChanges();
        return new World(p.Id, signature.Id, living);
    }

    private static object Line(World w) => new
    {
        packageId = w.PackageId, scope = "BOTH", tierId = w.Signature, rooms = 3,
        roomTypes = new[] { w.Living, w.Living, w.Living }, areas = Array.Empty<Guid>(), addOns = Array.Empty<object>(),
    };

    private static object RuleBody(string name, string type, decimal value, int priority, int fromDays = -5, int toDays = 5) => new
    {
        name, type, value, priority,
        validFrom = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(fromDays),
        validTo = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(toDays),
    };

    private static async Task AddRule(HttpClient admin, object body) =>
        (await admin.PostAsJsonAsync(Rules, body)).StatusCode.Should().Be(HttpStatusCode.Created);

    [Fact]
    public async Task Summary_WhenEligibleRules_ShouldShowEachDiscountByNameWithSavings()
    {
        using var app = NewApp();
        var w = Seed(app);
        var admin = await Staff(app, StaffRole.CentralAdmin);
        await AddRule(admin, RuleBody("Welcome offer", "FIRST_TIME", 5, 1));
        await AddRule(admin, RuleBody("Autumn promo", "PROMO", 10, 2));
        await AddRule(admin, RuleBody("Expired promo", "PROMO", 20, 3, -20, -2));
        await AddRule(admin, RuleBody("Multi-home", "MULTI_HOME", 7, 4));
        var c = await Customer(app);

        var res = await c.PostAsJsonAsync(Summary, new { lines = new[] { Line(w) } });

        res.StatusCode.Should().Be(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        var j = await Json(res);
        j.GetProperty("subtotal").GetProperty("minor").GetInt64().Should().Be(99000);
        var d = j.GetProperty("discounts");
        d.GetArrayLength().Should().Be(2);
        d[0].GetProperty("name").GetString().Should().Be("Welcome offer");
        d[0].GetProperty("savings").GetProperty("minor").GetInt64().Should().Be(4950);
        d[1].GetProperty("name").GetString().Should().Be("Autumn promo");
        d[1].GetProperty("savings").GetProperty("minor").GetInt64().Should().Be(9900);
        j.GetProperty("discountTotal").GetProperty("minor").GetInt64().Should().Be(14850);
        j.GetProperty("totalDue").GetProperty("minor").GetInt64().Should().Be(99000 - 14850);
        j.GetProperty("capApplied").GetBoolean().Should().BeFalse();
        j.GetProperty("cap").GetProperty("maxDiscountPct").GetDecimal().Should().Be(30m);
        j.GetProperty("lines")[0].GetProperty("package").GetString().Should().Be("Fall Cozy Home");
    }

    [Fact]
    public async Task Summary_WhenQuoteIdOrLinesGiven_ShouldReturnSameDiscountsAsFrozenQuoteTotals()
    {
        using var app = NewApp();
        var w = Seed(app);
        var admin = await Staff(app, StaffRole.CentralAdmin);
        await AddRule(admin, RuleBody("Autumn promo", "PROMO", 10, 1));
        var c = await Customer(app);
        var quote = await Json(await c.PostAsJsonAsync("/api/v1/pricing/quote", new { lines = new[] { Line(w) } }));
        var id = quote.GetProperty("quoteId").GetString();
        quote.GetProperty("discounts").GetArrayLength().Should().Be(0); // the frozen quote stays undiscounted

        var byId = await Json(await c.PostAsJsonAsync(Summary, new { quoteId = id }));
        var byLines = await Json(await c.PostAsJsonAsync(Summary, new { lines = new[] { Line(w) } }));

        byId.GetProperty("quoteId").GetString().Should().Be(id);
        byId.GetProperty("discountTotal").GetProperty("minor").GetInt64().Should().Be(9900);
        byLines.GetProperty("discountTotal").GetProperty("minor").GetInt64().Should().Be(9900);
        byLines.GetProperty("totalDue").GetProperty("minor").GetInt64().Should().Be(byId.GetProperty("totalDue").GetProperty("minor").GetInt64());
    }

    [Fact]
    public async Task Summary_WhenSumExceedsCap_ShouldCapTotalInPriorityOrderAndRaisingCapAppliesFullStack()
    {
        using var app = NewApp();
        var w = Seed(app);
        var admin = await Staff(app, StaffRole.CentralAdmin);
        await AddRule(admin, RuleBody("Third", "PROMO", 12, 30));
        await AddRule(admin, RuleBody("First", "FIRST_TIME", 20, 10));
        await AddRule(admin, RuleBody("Second", "PROMO", 15, 20));
        var c = await Customer(app);

        var capped = await Json(await c.PostAsJsonAsync(Summary, new { lines = new[] { Line(w) } }));

        capped.GetProperty("capApplied").GetBoolean().Should().BeTrue();
        capped.GetProperty("discountTotal").GetProperty("minor").GetInt64().Should().Be(29700); // 30% of 99000
        capped.GetProperty("discounts").EnumerateArray().Select(x => x.GetProperty("name").GetString()).Should().Equal("First", "Second", "Third");
        capped.GetProperty("discounts").EnumerateArray().Select(x => x.GetProperty("savings").GetProperty("minor").GetInt64()).Should().Equal(19800L, 9900L, 0L);

        (await admin.PutAsJsonAsync(Cap, new { maxDiscountPct = 60 })).StatusCode.Should().Be(HttpStatusCode.OK);
        var raised = await Json(await c.PostAsJsonAsync(Summary, new { lines = new[] { Line(w) } }));
        raised.GetProperty("capApplied").GetBoolean().Should().BeFalse();
        raised.GetProperty("discountTotal").GetProperty("minor").GetInt64().Should().Be(46530);
    }

    [Fact]
    public async Task Summary_WhenInputBadOrUnknownOrNotSignedIn_ShouldReturnErrors()
    {
        using var app = NewApp();
        var w = Seed(app);
        var c = await Customer(app);

        (await app.CreateClient().PostAsJsonAsync(Summary, new { quoteId = "q_1" })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await c.PostAsJsonAsync(Summary, new { })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await c.PostAsJsonAsync(Summary, new { quoteId = "q_1", lines = new[] { Line(w) } })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await c.PostAsJsonAsync(Summary, new { lines = Array.Empty<object>() })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await c.PostAsJsonAsync(Summary, new { quoteId = "q_unknown" })).StatusCode.Should().Be(HttpStatusCode.NotFound);
        var rejected = await c.PostAsJsonAsync(Summary, new { lines = new[] { new { packageId = Guid.NewGuid(), scope = "BOTH", rooms = 3 } } });
        rejected.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await Json(rejected)).GetProperty("code").GetString().Should().Be("PACKAGE_NOT_AVAILABLE");
    }

    [Fact]
    public async Task Summary_WhenQuoteBelongsToAnotherCustomer_ShouldReturn404()
    {
        using var app = NewApp();
        var w = Seed(app);
        var owner = await Customer(app);
        var id = (await Json(await owner.PostAsJsonAsync("/api/v1/pricing/quote", new { lines = new[] { Line(w) } }))).GetProperty("quoteId").GetString();

        (await (await Customer(app)).PostAsJsonAsync(Summary, new { quoteId = id })).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Admin_ShouldCreateListAndUpdateRules_AndValidate()
    {
        using var app = NewApp();
        var admin = await Staff(app, StaffRole.CentralAdmin);

        var created = await admin.PostAsJsonAsync(Rules, RuleBody("Multi-season", "MULTI_SEASON", 10, 2));
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var rule = await Json(created);
        rule.GetProperty("type").GetString().Should().Be("MULTI_SEASON");
        rule.GetProperty("eligibility").GetProperty("minCount").GetInt32().Should().Be(2);
        var id = rule.GetProperty("id").GetGuid();

        var updated = await admin.PutAsJsonAsync($"{Rules}/{id}", RuleBody("Renamed", "PROMO", 12.5m, 1));
        updated.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Json(updated)).GetProperty("version").GetInt32().Should().Be(2);
        (await Json(await admin.GetAsync(Rules))).GetProperty("rules")[0].GetProperty("name").GetString().Should().Be("Renamed");

        var bad = await admin.PostAsJsonAsync(Rules, new { name = "", type = "NOPE", value = 500 });
        bad.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Json(bad)).GetProperty("errors").TryGetProperty("type", out _).Should().BeTrue();
        (await admin.PutAsJsonAsync($"{Rules}/{Guid.NewGuid()}", RuleBody("X", "PROMO", 5, 1))).StatusCode.Should().Be(HttpStatusCode.NotFound);

        (await Json(await admin.GetAsync(Cap))).GetProperty("maxDiscountPct").GetDecimal().Should().Be(30m);
        (await admin.PutAsJsonAsync(Cap, new { maxDiscountPct = 150 })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData(StaffRole.LocationAdmin)]
    [InlineData(StaffRole.LocationCrewManager)]
    public async Task Admin_WhenLocationStaff_ShouldReturn403(StaffRole role)
    {
        using var app = NewApp();
        var c = await Staff(app, role);

        (await c.GetAsync(Rules)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await c.PostAsJsonAsync(Rules, RuleBody("Hack", "PROMO", 90, 1))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await c.PutAsJsonAsync($"{Rules}/{Guid.NewGuid()}", RuleBody("Hack", "PROMO", 90, 1))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await c.GetAsync(Cap)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await c.PutAsJsonAsync(Cap, new { maxDiscountPct = 100 })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Admin_WhenAnonymousOrCustomerToken_ShouldReturn401Or403()
    {
        using var app = NewApp();
        (await app.CreateClient().GetAsync(Rules)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await app.CreateClient().PutAsJsonAsync(Cap, new { maxDiscountPct = 100 })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var customer = await Customer(app);
        (await customer.GetAsync(Rules)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await customer.PostAsJsonAsync(Rules, RuleBody("Hack", "PROMO", 90, 1))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
