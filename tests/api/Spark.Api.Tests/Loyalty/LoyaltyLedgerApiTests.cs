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
using Spark.Domain.Identity;
using Spark.Infrastructure.Persistence;

namespace Spark.Api.Tests.Loyalty;

public class LoyaltyLedgerApiTests
{
    private const string Password = "Correct-Horse-9";
    private const string Me = "/api/v1/me/loyalty";
    private const string Admin = "/api/v1/admin/loyalty";

    private static SparkApiFactory NewApp() => new("InMemory", "loy-" + Guid.NewGuid());

    private static async Task<JsonElement> Json(HttpResponseMessage r) => JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;

    private sealed record Customer(HttpClient Client, Guid Id);

    private static async Task<Customer> NewCustomer(SparkApiFactory f)
    {
        var c = f.CreateClient();
        var email = $"api-{Guid.NewGuid():N}@example.com";
        (await c.PostAsJsonAsync("/api/v1/auth/register", new { email, password = Password, name = "Jordan Rivera" })).StatusCode.Should().Be(HttpStatusCode.Accepted);
        var res = await c.PostAsJsonAsync("/api/v1/auth/signin", new { email, password = Password });
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await Json(res)).GetProperty("refreshToken").GetString());
        using var scope = f.Services.CreateScope();
        var id = await scope.ServiceProvider.GetRequiredService<SparkDbContext>().Set<Account>().Where(a => a.Email == email).Select(a => a.Id).SingleAsync();
        return new Customer(c, id);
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

    private static Task<HttpResponseMessage> Earn(HttpClient admin, Guid account, string order, string tier, long minor, string line = "L1", DateTimeOffset? at = null) =>
        admin.PostAsJsonAsync($"{Admin}/earn", new { accountId = account, orderRef = order, lineRef = line, tierCode = tier, eligibleMinor = minor, completedAt = at });

    // AC-050
    [Fact]
    public async Task Earn_WhenServiceComplete_ShouldCreditTierRatePointsShownOnOrder()
    {
        using var app = NewApp();
        var admin = await Staff(app, StaffRole.CentralAdmin);
        var c = await NewCustomer(app);

        var res = await Earn(admin, c.Id, "SP-1", "PREMIUM", 64000);

        res.StatusCode.Should().Be(HttpStatusCode.Created, await res.Content.ReadAsStringAsync());
        (await Json(res)).GetProperty("pointsEarned").GetInt32().Should().Be(1280);
        var order = await Json(await c.Client.GetAsync($"{Me}/orders/SP-1"));
        order.GetProperty("pointsEarned").GetInt32().Should().Be(1280);
    }

    [Fact]
    public async Task Earn_WhenRepeated_ShouldBeIdempotent()
    {
        using var app = NewApp();
        var admin = await Staff(app, StaffRole.CentralAdmin);
        var c = await NewCustomer(app);
        await Earn(admin, c.Id, "SP-1", "SIGNATURE", 10000);

        var again = await Earn(admin, c.Id, "SP-1", "SIGNATURE", 10000);

        again.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Json(again)).GetProperty("alreadyCredited").GetBoolean().Should().BeTrue();
        (await Json(await c.Client.GetAsync(Me))).GetProperty("balance").GetInt32().Should().Be(150);
    }

    [Fact]
    public async Task Earn_WhenInvalid_ShouldReturn400WithFieldErrors()
    {
        using var app = NewApp();
        var admin = await Staff(app, StaffRole.CentralAdmin);
        var c = await NewCustomer(app);

        var res = await Earn(admin, c.Id, "SP-1", "GOLD", -5);

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var j = await Json(res);
        j.GetProperty("code").GetString().Should().Be("VALIDATION_FAILED");
        j.GetProperty("errors").TryGetProperty("tierCode", out _).Should().BeTrue();
    }

    // AC-051
    [Fact]
    public async Task Redeem_WhenEnoughPoints_ShouldReduceBalanceAndPayable()
    {
        using var app = NewApp();
        var admin = await Staff(app, StaffRole.CentralAdmin);
        var c = await NewCustomer(app);
        await Earn(admin, c.Id, "SP-1", "PREMIUM", 50000); // 1000

        var res = await c.Client.PostAsJsonAsync($"{Me}/redeem", new { orderRef = "SP-2", rewardId = "REWARD_25", payableMinor = 20000 });

        res.StatusCode.Should().Be(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        var j = await Json(res);
        j.GetProperty("balance").GetInt32().Should().Be(500);
        j.GetProperty("pointsRedeemed").GetInt32().Should().Be(500);
        j.GetProperty("payableAfter").GetProperty("minor").GetInt64().Should().Be(17500);
        (await Json(await c.Client.GetAsync($"{Me}/orders/SP-2"))).GetProperty("pointsRedeemed").GetInt32().Should().Be(500);
    }

    [Fact]
    public async Task Redeem_WhenRepeatedForSameOrder_ShouldNotChargePointsTwice()
    {
        using var app = NewApp();
        var admin = await Staff(app, StaffRole.CentralAdmin);
        var c = await NewCustomer(app);
        await Earn(admin, c.Id, "SP-1", "PREMIUM", 100000);
        var body = new { orderRef = "SP-2", rewardId = "REWARD_25" };
        await c.Client.PostAsJsonAsync($"{Me}/redeem", body);

        var again = await c.Client.PostAsJsonAsync($"{Me}/redeem", body);

        again.StatusCode.Should().Be(HttpStatusCode.OK);
        var j = await Json(again);
        j.GetProperty("alreadyRedeemed").GetBoolean().Should().BeTrue();
        j.GetProperty("balance").GetInt32().Should().Be(1500);
        (await c.Client.PostAsJsonAsync($"{Me}/redeem", new { orderRef = "SP-2", rewardId = "REWARD_60" })).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Redeem_WhenNotEnoughPoints_ShouldReturn422()
    {
        using var app = NewApp();
        var c = await NewCustomer(app);

        var res = await c.Client.PostAsJsonAsync($"{Me}/redeem", new { orderRef = "SP-2", rewardId = "REWARD_25" });

        res.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await Json(res)).GetProperty("code").GetString().Should().Be("INSUFFICIENT_POINTS");
    }

    [Fact]
    public async Task Redeem_WhenUnknownReward_ShouldReturn400()
    {
        using var app = NewApp();
        var c = await NewCustomer(app);
        (await c.Client.PostAsJsonAsync($"{Me}/redeem", new { orderRef = "SP-2", rewardId = "NOPE" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await c.Client.PostAsJsonAsync($"{Me}/redeem", new { })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Redeem_ShouldUseOnlyTheSignedInCustomersPoints()
    {
        using var app = NewApp();
        var admin = await Staff(app, StaffRole.CentralAdmin);
        var rich = await NewCustomer(app);
        var other = await NewCustomer(app);
        await Earn(admin, rich.Id, "SP-1", "PREMIUM", 100000);

        (await other.Client.PostAsJsonAsync($"{Me}/redeem", new { orderRef = "SP-2", rewardId = "REWARD_25" })).StatusCode
            .Should().Be(HttpStatusCode.UnprocessableEntity);
        (await other.Client.GetAsync($"{Me}/orders/SP-1")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // AC-052
    [Fact]
    public async Task Refund_WhenEarnedAndRedeemed_ShouldReverseAndRestore()
    {
        using var app = NewApp();
        var admin = await Staff(app, StaffRole.CentralAdmin);
        var c = await NewCustomer(app);
        await Earn(admin, c.Id, "SP-0", "PREMIUM", 100000); // 2000
        await Earn(admin, c.Id, "SP-9", "SIGNATURE", 20000); // +300
        await c.Client.PostAsJsonAsync($"{Me}/redeem", new { orderRef = "SP-9", rewardId = "REWARD_25" }); // 1800

        var res = await admin.PostAsJsonAsync($"{Admin}/refund", new { accountId = c.Id, orderRef = "SP-9" });

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var j = await Json(res);
        (j.GetProperty("pointsReversed").GetInt32(), j.GetProperty("pointsRestored").GetInt32(), j.GetProperty("balance").GetInt32()).Should().Be((300, 500, 2000));
        (await Json(await admin.PostAsJsonAsync($"{Admin}/refund", new { accountId = c.Id, orderRef = "SP-9" }))).GetProperty("alreadyRefunded").GetBoolean().Should().BeTrue();
        (await Json(await c.Client.GetAsync(Me))).GetProperty("balance").GetInt32().Should().Be(2000);
    }

    [Fact]
    public async Task Refund_WhenUnknownOrderOrMissingRef_ShouldReturn404Or400()
    {
        using var app = NewApp();
        var admin = await Staff(app, StaffRole.CentralAdmin);
        var c = await NewCustomer(app);
        (await admin.PostAsJsonAsync($"{Admin}/refund", new { accountId = c.Id, orderRef = "SP-404" })).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await admin.PostAsJsonAsync($"{Admin}/refund", new { accountId = c.Id })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    // AC-053
    [Fact]
    public async Task GetLoyalty_WhenSignedIn_ShouldShowBalanceRatesAndDatedActivity()
    {
        using var app = NewApp();
        var admin = await Staff(app, StaffRole.CentralAdmin);
        var c = await NewCustomer(app);
        await Earn(admin, c.Id, "SP-1", "ESSENTIAL", 28000, "L1", DateTimeOffset.UtcNow.AddDays(-30));
        await Earn(admin, c.Id, "SP-2", "SIGNATURE", 64000);

        var j = await Json(await c.Client.GetAsync(Me));

        j.GetProperty("balance").GetInt32().Should().Be(280 + 960);
        var activity = j.GetProperty("activity").EnumerateArray().ToList();
        activity.Select(a => a.GetProperty("orderRef").GetString()).Should().Equal("SP-2", "SP-1");
        activity[1].GetProperty("at").GetDateTimeOffset().Should().BeBefore(DateTimeOffset.UtcNow.AddDays(-29));
        j.GetProperty("rates").EnumerateArray().Select(r => r.GetProperty("earnRate").GetDecimal()).Should().Equal(1m, 1.5m, 2m);
    }

    [Fact]
    public async Task GetLoyalty_WhenNewCustomer_ShouldShowZeroAndNoActivity()
    {
        using var app = NewApp();
        var c = await NewCustomer(app);
        var j = await Json(await c.Client.GetAsync(Me));
        j.GetProperty("balance").GetInt32().Should().Be(0);
        j.GetProperty("activity").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Rewards_WhenSignedIn_ShouldListRewards()
    {
        using var app = NewApp();
        var c = await NewCustomer(app);
        var j = await Json(await c.Client.GetAsync($"{Me}/rewards"));
        j.GetProperty("rewards").EnumerateArray().Select(r => r.GetProperty("points").GetInt32()).Should().Equal(500, 1200);
    }

    [Theory]
    [InlineData("GET", "/me/loyalty")]
    [InlineData("GET", "/me/loyalty/rewards")]
    [InlineData("GET", "/me/loyalty/orders/SP-1")]
    [InlineData("POST", "/me/loyalty/redeem")]
    public async Task CustomerRoutes_WhenNotSignedIn_ShouldReturn401(string method, string path)
    {
        using var app = NewApp();
        var res = await app.CreateClient().SendAsync(new HttpRequestMessage(new HttpMethod(method), "/api/v1" + path) { Content = method == "POST" ? JsonContent.Create(new { }) : null });
        res.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task CustomerRoutes_WhenTokenInvalid_ShouldReturn401()
    {
        using var app = NewApp();
        var c = app.CreateClient();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "not-a-session");
        (await c.GetAsync(Me)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // Authorization of staff routes
    [Fact]
    public async Task AdminRoutes_WhenAnonymousOrNoPermission_ShouldDeny()
    {
        using var app = NewApp();
        var c = await NewCustomer(app);
        var anon = app.CreateClient();
        var crew = await Staff(app, StaffRole.LocationCrewManager);

        (await anon.GetAsync($"{Admin}/rates")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await Earn(anon, c.Id, "SP-1", "PREMIUM", 100)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await Earn(crew, c.Id, "SP-1", "PREMIUM", 100)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await crew.PostAsJsonAsync($"{Admin}/refund", new { accountId = c.Id, orderRef = "SP-1" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await crew.PutAsJsonAsync($"{Admin}/rates", new { tierCode = "ESSENTIAL", earnRate = 1 })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await c.Client.PostAsJsonAsync($"{Admin}/earn", new { accountId = c.Id, orderRef = "SP-1", lineRef = "L", tierCode = "PREMIUM", eligibleMinor = 1000000 })).StatusCode
            .Should().Be(HttpStatusCode.Forbidden, "a customer session is not a staff session");
    }

    // AC-054
    [Fact]
    public async Task Rates_WhenChanged_ShouldApplyOnlyToLaterCompletionsAndKeepTierOrder()
    {
        using var app = NewApp();
        var admin = await Staff(app, StaffRole.CentralAdmin);
        var c = await NewCustomer(app);
        await Earn(admin, c.Id, "SP-1", "SIGNATURE", 10000);

        var put = await admin.PutAsJsonAsync($"{Admin}/rates", new { tierCode = "SIGNATURE", earnRate = 1.8, effectiveFrom = DateTimeOffset.UtcNow.AddDays(5) });
        put.StatusCode.Should().Be(HttpStatusCode.OK, await put.Content.ReadAsStringAsync());
        var early = await Earn(admin, c.Id, "SP-2", "SIGNATURE", 10000);
        var later = await Earn(admin, c.Id, "SP-3", "SIGNATURE", 10000, "L1", DateTimeOffset.UtcNow.AddDays(6));

        (await Json(early)).GetProperty("pointsEarned").GetInt32().Should().Be(150);
        (await Json(later)).GetProperty("pointsEarned").GetInt32().Should().Be(180);
        (await Json(await c.Client.GetAsync($"{Me}/orders/SP-1"))).GetProperty("pointsEarned").GetInt32().Should().Be(150);

        var bad = await admin.PutAsJsonAsync($"{Admin}/rates", new { tierCode = "ESSENTIAL", earnRate = 5 });
        bad.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await Json(bad)).GetProperty("code").GetString().Should().Be("TIER_RATE_ORDER");
        (await admin.PutAsJsonAsync($"{Admin}/rates", new { tierCode = "ESSENTIAL", earnRate = -1 })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Json(await admin.GetAsync($"{Admin}/rates"))).GetProperty("rates").GetArrayLength().Should().Be(3);
    }
}
