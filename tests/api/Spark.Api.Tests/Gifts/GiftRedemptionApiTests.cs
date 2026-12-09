using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Spark.Api.Tests.Health;
using Spark.Domain.Catalog;
using Spark.Domain.Gifts;
using Spark.Domain.Locations;
using Spark.Infrastructure.Persistence;

namespace Spark.Api.Tests.Gifts;

public class GiftRedemptionApiTests
{
    private sealed record World(string Token, Guid Living, Guid Kitchen, Guid GiftId);

    private static SparkApiFactory NewApp() => new("InMemory", "giftredeem-" + Guid.NewGuid());

    private static async Task<JsonElement> Json(HttpResponseMessage r) => JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;

    private static string Url(string token, string suffix = "") => $"/api/v1/gifts/{token}{suffix}";

    private static World Seed(SparkApiFactory app, string scope = "BOTH", bool sent = true, DateTimeOffset? sentAt = null)
    {
        using var scopeSvc = app.Services.CreateScope();
        var db = scopeSvc.ServiceProvider.GetRequiredService<SparkDbContext>();
        var living = RoomType.Create(AreaKind.Interior, "Living room");
        var kitchen = RoomType.Create(AreaKind.Interior, "Kitchen");
        db.Set<RoomType>().AddRange(living, kitchen);
        db.Set<Location>().Add(Location.Create("Plano", "America/Chicago", ["75074"], 2));
        var now = DateTimeOffset.UtcNow;
        var gift = Gift.Create(Guid.NewGuid(), Guid.NewGuid(), "priya@example.com", "Priya", "Happy housewarming!", DateOnly.FromDateTime(DateTime.UtcNow),
            Guid.NewGuid(), "Spring Signature", "Spring", 2027, scope, null, scope == "EXTERIOR" ? null : 2, [], [], [], 1, now.AddDays(-5));
        if (sent)
        {
            gift.MarkPaid(now.AddDays(-4));
            gift.MarkSent(sentAt ?? now.AddDays(-1));
        }
        db.Set<Gift>().Add(gift);
        db.SaveChanges();
        return new World(gift.Token, living.Id, kitchen.Id, gift.Id);
    }

    private static async Task<string> FirstDate(HttpClient c, string token)
    {
        var j = await Json(await c.GetAsync(Url(token, "?zip=75074")));
        return j.GetProperty("serviceArea").GetProperty("dates")[0].GetString()!;
    }

    private static object Body(World w, string date, string zip = "75074") => new
    {
        address = new { street = "1200 Peachtree St NE", city = "Plano", zip },
        roomTypes = new[] { w.Living, w.Kitchen },
        date,
    };

    // AC-075
    [Fact]
    public async Task Get_WhenLinkValid_ShouldShowTheGiftWithoutSignIn()
    {
        using var app = NewApp();
        var w = Seed(app);
        var c = app.CreateClient();

        var res = await c.GetAsync(Url(w.Token));

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var j = await Json(res);
        j.GetProperty("packageName").GetString().Should().Be("Spring Signature");
        j.GetProperty("recipientName").GetString().Should().Be("Priya");
        j.GetProperty("message").GetString().Should().Be("Happy housewarming!");
        j.GetProperty("needsRoomTypes").GetBoolean().Should().BeTrue();
        j.GetProperty("roomTypes").GetArrayLength().Should().Be(2);
        j.GetProperty("serviceArea").ValueKind.Should().Be(JsonValueKind.Null);
    }

    // AC-075
    [Fact]
    public async Task Get_WithServedZip_ShouldListAvailableDates_AndUnservedZipShouldNot()
    {
        using var app = NewApp();
        var w = Seed(app);
        var c = app.CreateClient();

        var served = (await Json(await c.GetAsync(Url(w.Token, "?zip=75074")))).GetProperty("serviceArea");
        var unserved = (await Json(await c.GetAsync(Url(w.Token, "?zip=99999")))).GetProperty("serviceArea");

        served.GetProperty("serviceable").GetBoolean().Should().BeTrue();
        served.GetProperty("locationName").GetString().Should().Be("Plano");
        served.GetProperty("dates").GetArrayLength().Should().BeGreaterThan(0);
        unserved.GetProperty("serviceable").GetBoolean().Should().BeFalse();
        unserved.GetProperty("dates").GetArrayLength().Should().Be(0);
    }

    // AC-075
    [Fact]
    public async Task Redeem_WhenValid_ShouldCreateTheBookingAtTheLocation()
    {
        using var app = NewApp();
        var w = Seed(app);
        var c = app.CreateClient();
        var date = await FirstDate(c, w.Token);

        var res = await c.PostAsJsonAsync(Url(w.Token, "/redeem"), Body(w, date));

        res.StatusCode.Should().Be(HttpStatusCode.Created, await res.Content.ReadAsStringAsync());
        var j = await Json(res);
        j.GetProperty("locationName").GetString().Should().Be("Plano");
        j.GetProperty("serviceDate").GetString().Should().Be(date);
        using var scope = app.Services.CreateScope();
        var b = scope.ServiceProvider.GetRequiredService<SparkDbContext>().Set<GiftRedemption>().Single();
        b.GiftId.Should().Be(w.GiftId);
        b.Zip.Should().Be("75074");
        b.RoomTypes.Should().BeEquivalentTo(new[] { w.Living, w.Kitchen });
    }

    // AC-075
    [Fact]
    public async Task Redeem_WhenAddressOutsideServiceArea_ShouldReturn422AndCreateNoBooking()
    {
        using var app = NewApp();
        var w = Seed(app);
        var c = app.CreateClient();
        var date = await FirstDate(c, w.Token);

        var res = await c.PostAsJsonAsync(Url(w.Token, "/redeem"), Body(w, date, zip: "99999"));

        res.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await Json(res)).GetProperty("code").GetString().Should().Be("OUT_OF_SERVICE_AREA");
        NoBookings(app);
    }

    // AC-075
    [Fact]
    public async Task Redeem_WhenRoomTypesMissingOrDateNotOffered_ShouldBeRejected()
    {
        using var app = NewApp();
        var w = Seed(app);
        var c = app.CreateClient();
        var date = await FirstDate(c, w.Token);

        var noRooms = await c.PostAsJsonAsync(Url(w.Token, "/redeem"), new { address = new { street = "1 Main", city = "Plano", zip = "75074" }, date });
        var badDate = await c.PostAsJsonAsync(Url(w.Token, "/redeem"), Body(w, DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd")));

        noRooms.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Json(noRooms)).GetProperty("errors").TryGetProperty("roomTypes", out _).Should().BeTrue();
        badDate.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        NoBookings(app);
    }

    // AC-075
    [Fact]
    public async Task Redeem_WhenPackageIsExteriorOnly_ShouldNotNeedRoomTypes()
    {
        using var app = NewApp();
        var w = Seed(app, scope: "EXTERIOR");
        var c = app.CreateClient();
        var date = await FirstDate(c, w.Token);

        var res = await c.PostAsJsonAsync(Url(w.Token, "/redeem"), new { address = new { street = "1 Main", city = "Plano", zip = "75074" }, date });

        res.StatusCode.Should().Be(HttpStatusCode.Created, await res.Content.ReadAsStringAsync());
    }

    // AC-076
    [Fact]
    public async Task Open_WhenTokenUnknown_ShouldReturn404AndRedeemCreateNothing()
    {
        using var app = NewApp();
        var w = Seed(app);
        var c = app.CreateClient();

        (await c.GetAsync(Url("unknown-token"))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        var res = await c.PostAsJsonAsync(Url("unknown-token", "/redeem"), Body(w, "2030-01-01"));

        res.StatusCode.Should().Be(HttpStatusCode.NotFound);
        NoBookings(app);
    }

    // AC-076
    [Fact]
    public async Task Open_WhenAlreadyRedeemed_ShouldReturn410AndNotCreateASecondBooking()
    {
        using var app = NewApp();
        var w = Seed(app);
        var c = app.CreateClient();
        var date = await FirstDate(c, w.Token);
        (await c.PostAsJsonAsync(Url(w.Token, "/redeem"), Body(w, date))).StatusCode.Should().Be(HttpStatusCode.Created);

        (await c.GetAsync(Url(w.Token))).StatusCode.Should().Be(HttpStatusCode.Gone);
        var again = await c.PostAsJsonAsync(Url(w.Token, "/redeem"), Body(w, date));

        again.StatusCode.Should().Be(HttpStatusCode.Gone);
        using var scope = app.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<SparkDbContext>().Set<GiftRedemption>().Count().Should().Be(1);
    }

    // AC-076
    [Fact]
    public async Task Open_WhenLinkExpiredOrGiftNotSent_ShouldReturn410()
    {
        using var expiredApp = NewApp();
        var expired = Seed(expiredApp, sentAt: DateTimeOffset.UtcNow.AddDays(-(GiftRedemption.LinkValidDays + 5)));
        using var unsentApp = NewApp();
        var unsent = Seed(unsentApp, sent: false);

        (await expiredApp.CreateClient().GetAsync(Url(expired.Token))).StatusCode.Should().Be(HttpStatusCode.Gone);
        var res = await unsentApp.CreateClient().PostAsJsonAsync(Url(unsent.Token, "/redeem"), Body(unsent, "2030-01-01"));

        res.StatusCode.Should().Be(HttpStatusCode.Gone);
        NoBookings(expiredApp);
        NoBookings(unsentApp);
    }

    private static void NoBookings(SparkApiFactory app)
    {
        using var scope = app.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<SparkDbContext>().Set<GiftRedemption>().Should().BeEmpty();
    }
}
