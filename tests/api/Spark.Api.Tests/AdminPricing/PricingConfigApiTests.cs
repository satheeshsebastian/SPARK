using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Spark.Api.Tests.Health;
using Spark.Application.AdminPricing;
using Spark.Application.Identity;
using Spark.Domain.Audit;
using Spark.Domain.Authorization;
using Spark.Infrastructure.Persistence;

namespace Spark.Api.Tests.AdminPricing;

public class PricingConfigApiTests
{
    private const string Password = "Correct-Horse-9";
    private const string Config = "/api/v1/admin/pricing/config";

    private static SparkApiFactory NewApp() => new("InMemory", "pricing-config-" + Guid.NewGuid());

    private static void Seed(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> app, StaffRole role, string email, string name = "Test Staff")
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
        db.Set<StaffUser>().Add(StaffUser.Create(email, name, hasher.Hash(Password), role, role == StaffRole.CentralAdmin ? [] : [Guid.NewGuid()]));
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
        Seed(app, StaffRole.CentralAdmin, "central@spark.example", "Alex Chen");
        return await SignedIn(app, "central@spark.example");
    }

    private static async Task<JsonElement> Json(HttpResponseMessage r) => JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;

    private static string Day(int offset) => DateTime.UtcNow.Date.AddDays(offset).ToString("yyyy-MM-dd");

    // ---- AC-087 -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Put_WhenCentralAdmin_ShouldSaveVersionAndGetReturnsItOnItsDate()
    {
        using var app = NewApp();
        var c = await Central(app);
        var addOn = Guid.NewGuid();
        var effective = Day(10);

        var put = await c.PutAsJsonAsync(Config, new
        {
            effectiveFrom = effective,
            giftTerms = "Gifts are non-refundable once sent.",
            addOnPrices = new[] { new { addOnId = addOn, price = 4500 } },
            fees = new[] { new { code = "service_fee", amount = 1500 } },
            discountCapPct = 20,
            loyaltyRates = new[] { new { tierCode = "premium", earnRate = 2.5 } },
        });

        put.StatusCode.Should().Be(HttpStatusCode.OK);
        var saved = (await Json(put)).GetProperty("config");
        saved.GetProperty("version").GetInt32().Should().Be(1);
        saved.GetProperty("fees")[0].GetProperty("code").GetString().Should().Be("SERVICE_FEE");
        var before = await Json(await c.GetAsync($"{Config}?asOf={Day(9)}"));
        before.GetProperty("active").GetProperty("version").GetInt32().Should().Be(0);
        var on = await Json(await c.GetAsync($"{Config}?asOf={effective}"));
        on.GetProperty("active").GetProperty("version").GetInt32().Should().Be(1);
        on.GetProperty("active").GetProperty("giftTerms").GetString().Should().Be("Gifts are non-refundable once sent.");
        on.GetProperty("active").GetProperty("addOnPrices")[0].GetProperty("price").GetInt64().Should().Be(4500);
        on.GetProperty("active").GetProperty("loyaltyRates").EnumerateArray()
            .First(r => r.GetProperty("tierCode").GetString() == "PREMIUM").GetProperty("earnRate").GetDecimal().Should().Be(2.5m);
        on.GetProperty("versions").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task Put_WhenEffectiveToday_ShouldChangeTheLiveCap()
    {
        using var app = NewApp();
        var c = await Central(app);

        (await c.PutAsJsonAsync(Config, new { effectiveFrom = Day(0), discountCapPct = 20 })).StatusCode.Should().Be(HttpStatusCode.OK);

        var cap = await Json(await c.GetAsync("/api/v1/admin/discount-cap"));
        cap.GetProperty("maxDiscountPct").GetDecimal().Should().Be(20m);
    }

    [Fact]
    public async Task Put_WhenInvalid_ShouldReturn400WithFieldErrors()
    {
        using var app = NewApp();
        var c = await Central(app);

        var res = await c.PutAsJsonAsync(Config, new { effectiveFrom = Day(-3), discountCapPct = 150, fees = new[] { new { code = "", amount = 100 } } });

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var errors = (await Json(res)).GetProperty("errors");
        errors.TryGetProperty("effectiveFrom", out _).Should().BeTrue();
        errors.GetProperty("discountCapPct").GetString().Should().Be("Cap must be between 0 and 100.");
        errors.TryGetProperty("fees", out _).Should().BeTrue();
    }

    [Fact]
    public async Task Put_WhenNoBody_ShouldReturn400()
    {
        using var app = NewApp();
        var c = await Central(app);

        (await c.PutAsync(Config, null)).StatusCode.Should().BeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.UnsupportedMediaType);
    }

    [Fact]
    public async Task Put_WhenHigherTierEarnsLess_ShouldReturn422TierRateOrder()
    {
        using var app = NewApp();
        var c = await Central(app);

        var res = await c.PutAsJsonAsync(Config, new { effectiveFrom = Day(1), loyaltyRates = new[] { new { tierCode = "PREMIUM", earnRate = 0.8 } } });

        res.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await Json(res)).GetProperty("code").GetString().Should().Be("TIER_RATE_ORDER");
    }

    [Theory]
    [InlineData(StaffRole.LocationAdmin)]
    [InlineData(StaffRole.LocationCrewManager)]
    public async Task Endpoints_WhenNotCentralAdmin_ShouldReturn403(StaffRole role)
    {
        using var app = NewApp();
        Seed(app, role, "other@spark.example");
        var c = await SignedIn(app, "other@spark.example");

        (await c.GetAsync(Config)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await c.PutAsJsonAsync(Config, new { effectiveFrom = Day(1), discountCapPct = 10 })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await c.GetAsync("/api/v1/admin/audit")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Endpoints_WhenNotSignedIn_ShouldReturn401()
    {
        using var app = NewApp();
        var c = app.CreateClient();

        (await c.GetAsync(Config)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await c.GetAsync("/api/v1/admin/audit")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // ---- AC-088 -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task LaterVersion_ShouldNotChangeTheConfigurationInForceBeforeItsDate()
    {
        using var app = NewApp();
        var c = await Central(app);
        var addOn = Guid.NewGuid();
        await c.PutAsJsonAsync(Config, new { effectiveFrom = Day(0), giftTerms = "Original", addOnPrices = new[] { new { addOnId = addOn, price = 4000 } } });

        await c.PutAsJsonAsync(Config, new { effectiveFrom = Day(30), giftTerms = "Changed", addOnPrices = new[] { new { addOnId = addOn, price = 9900 } } });

        var now = (await Json(await c.GetAsync(Config))).GetProperty("active");
        now.GetProperty("version").GetInt32().Should().Be(1);
        now.GetProperty("giftTerms").GetString().Should().Be("Original");
        now.GetProperty("addOnPrices")[0].GetProperty("price").GetInt64().Should().Be(4000);
        using var scope = app.Services.CreateScope();
        var pinned = await scope.ServiceProvider.GetRequiredService<IPricingConfigService>().GetVersionAsync(1);
        pinned!.AddOnPrices[addOn].Should().Be(4000);
    }

    // ---- AC-089 -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Put_ShouldWriteAnAuditEntryWithActorTimeAndBeforeAfter()
    {
        using var app = NewApp();
        var c = await Central(app);

        var put = await c.PutAsJsonAsync(Config, new { effectiveFrom = Day(0), discountCapPct = 20 });

        var auditId = (await Json(put)).GetProperty("auditEntryId").GetGuid();
        var entries = (await Json(await c.GetAsync("/api/v1/admin/audit"))).GetProperty("entries");
        entries.GetArrayLength().Should().Be(1);
        var e = entries[0];
        e.GetProperty("id").GetGuid().Should().Be(auditId);
        e.GetProperty("actor").GetString().Should().Be("Alex Chen");
        e.GetProperty("area").GetString().Should().Be("PRICING");
        e.GetProperty("action").GetString().Should().Be("Discount cap");
        e.GetProperty("before").GetString().Should().Contain("30%");
        e.GetProperty("after").GetString().Should().Contain("20%");
        (DateTimeOffset.UtcNow - e.GetProperty("at").GetDateTimeOffset()).Should().BeLessThan(TimeSpan.FromMinutes(5));
    }

    [Fact]
    public async Task Audit_ShouldFilterByActorAreaAndDate_AndRejectAnUnknownArea()
    {
        using var app = NewApp();
        var c = await Central(app);
        await c.PutAsJsonAsync(Config, new { effectiveFrom = Day(0), discountCapPct = 20 });
        using (var scope = app.Services.CreateScope())
        {
            var admin = scope.ServiceProvider.GetRequiredService<SparkDbContext>().Set<StaffUser>().Single();
            await scope.ServiceProvider.GetRequiredService<IAuditLog>().RecordAsync(admin.Id, AuditEntry.AreaRefund, "Refund SP-10440 line 2", null, "$520.00");
        }

        async Task<int> Count(string query) => (await Json(await c.GetAsync("/api/v1/admin/audit" + query))).GetProperty("entries").GetArrayLength();

        (await Count("")).Should().Be(2);
        (await Count("?area=refund")).Should().Be(1);
        (await Count("?actor=alex")).Should().Be(2);
        (await Count("?actor=nobody")).Should().Be(0);
        (await Count($"?from={Day(1)}")).Should().Be(0);
        (await Count($"?from={Day(0)}&to={Day(0)}")).Should().Be(2);
        (await c.GetAsync("/api/v1/admin/audit?area=bogus")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
