using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Spark.Api.Tests.Health;
using Spark.Application.Identity;
using Spark.Domain.Authorization;
using Spark.Domain.Customers;
using Spark.Domain.Gifts;
using Spark.Domain.Identity;
using Spark.Domain.Locations;
using Spark.Domain.Loyalty;
using Spark.Domain.Operations;
using Spark.Domain.Orders;
using Spark.Domain.Payments;
using Spark.Infrastructure.Persistence;

namespace Spark.Api.Tests.Reporting;

public class RevenueReportApiTests
{
    private const string Password = "Correct-Horse-9";
    private const string Range = "from=2026-12-01&to=2026-12-31";
    private static readonly DateTimeOffset Paid = new(2026, 12, 1, 15, 0, 0, TimeSpan.Zero);

    private static async Task<JsonElement> Json(HttpResponseMessage r) => JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;

    private sealed record World(SparkApiFactory App, Location Plano, Location Austin);

    private static SnapshotMoney M(long minor) => new(minor);

    private static SnapshotLine Line(string package, string season, string tier, string scope, string home, long total, long addOn, IReadOnlyList<SnapshotDiscount> discounts) => new(
        Guid.NewGuid(), Guid.NewGuid(), package, 1, season.ToUpperInvariant(), season, 2026, tier, scope, ["Interior"], $"{package} ({scope})", null, home, null,
        new SnapshotInterior(3, 4, ["Living room"], M(50000), 1, M(13000), []), null, addOn == 0 ? [] : [new SnapshotAddOn("Extra wreath", 1, M(addOn), M(addOn))],
        M(total), discounts, new SnapshotTax(M(0), null, null), M(total));

    private static string Snapshot(SnapshotLine line) =>
        new OrderSnapshot(1, "pv_1", "USD", [line], M(line.Total.Minor), M(0), M(0), M(0), M(0), line.Total, null).ToJson();

    private static async Task<World> Seed()
    {
        var app = new SparkApiFactory("InMemory", "reports-" + Guid.NewGuid());
        var plano = Location.Create("Plano", "America/Chicago", ["75074"], 2);
        var austin = Location.Create("Austin", "America/Chicago", ["78701"], 2);
        var account = Guid.NewGuid();
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
        db.Set<Location>().AddRange(plano, austin);
        db.Set<CustomerHome>().AddRange(
            CustomerHome.Create(account, "Maple Lane", "412 Maple St", "Plano", "TX", "75074", HomeType.SingleFamily, 2400, null, Paid),
            CustomerHome.Create(account, "Austin Loft", "9 Congress Ave", "Austin", "TX", "78701", HomeType.Condo, 900, null, Paid));

        var fall = Line("Fall Cozy Home", "Fall", "SIGNATURE", "BOTH", "Maple Lane", 100000, 2500, [new SnapshotDiscount("Early bird", M(5000))]);
        var winter = Line("Retired Winter Glow", "Winter", "ESSENTIAL", "INTERIOR", "Austin Loft", 50000, 0, []);
        var plan = PaymentSession.Create(Guid.NewGuid(), account, Guid.NewGuid(), PayModes.Full, null, false, 1, 100000, 100000, "cs_" + Guid.NewGuid().ToString("N"), Snapshot(fall), Paid, TimeSpan.FromMinutes(30));
        var loft = PaymentSession.Create(Guid.NewGuid(), account, Guid.NewGuid(), PayModes.Full, null, false, 1, 50000, 50000, "cs_" + Guid.NewGuid().ToString("N"), Snapshot(winter), Paid, TimeSpan.FromMinutes(30));
        plan.Confirm("evt_" + Guid.NewGuid().ToString("N"), null, Paid);
        loft.Confirm("evt_" + Guid.NewGuid().ToString("N"), null, Paid.AddDays(1));
        db.Set<PaymentSession>().AddRange(plan, loft);
        db.Set<OrderRefund>().Add(OrderRefund.Create(plan.Id, plan.OrderNumber!, 10000, "Damaged item", Guid.NewGuid(), Guid.NewGuid(), Paid.AddDays(2)));
        db.Set<LoyaltyEntry>().AddRange(
            LoyaltyEntry.Earn(account, plan.OrderNumber!, "L1", "SIGNATURE", 100000, 1.5m, 1500, "Earned", Paid.AddDays(3)),
            LoyaltyEntry.Reversal(account, plan.OrderNumber!, 150, Paid.AddDays(4)));
        db.Set<GiftRedemption>().Add(GiftRedemption.Create(Guid.NewGuid(), plano.Id, "Plano", "412 Maple St", "Plano", "75074", [], new DateOnly(2026, 12, 20), Paid.AddDays(5)));
        await db.SaveChangesAsync();
        return new World(app, plano, austin);
    }

    private static HttpClient Staff(World w, StaffRole role, Location? location = null)
    {
        var email = $"staff-{Guid.NewGuid():N}@spark.example";
        using (var scope = w.App.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
            db.Set<StaffUser>().Add(StaffUser.Create(email, "Maria Lopez", hasher.Hash(Password), role, role == StaffRole.CentralAdmin ? [] : [(location ?? w.Plano).Id]));
            db.SaveChanges();
        }
        var c = w.App.CreateClient();
        var res = c.PostAsJsonAsync("/api/v1/staff/auth/signin", new { email, password = Password }).GetAwaiter().GetResult();
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var token = JsonDocument.Parse(res.Content.ReadAsStringAsync().GetAwaiter().GetResult()).RootElement.GetProperty("accessToken").GetString();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return c;
    }

    private static long Minor(JsonElement e, string name) => e.GetProperty(name).GetProperty("minor").GetInt64();

    // ---- auth floor ----
    [Fact]
    public async Task Reports_WhenSignedOutOrCrewManager_ShouldBeRefused()
    {
        var w = await Seed();
        using var _ = w.App;

        (await w.App.CreateClient().GetAsync("/api/v1/staff/reports/revenue-bookings")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await w.App.CreateClient().GetAsync("/api/v1/staff/reports/packages")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var crew = Staff(w, StaffRole.LocationCrewManager);
        (await crew.GetAsync($"/api/v1/staff/reports/revenue-bookings?{Range}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await crew.GetAsync($"/api/v1/staff/reports/packages?{Range}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    // ---- AC-095, AC-096 ----
    [Fact]
    public async Task RevenueBookings_WhenCentralAdmin_ShouldShowNetRevenueAndBookingsPerLocationAndSeason()
    {
        var w = await Seed();
        using var _ = w.App;

        var res = await Staff(w, StaffRole.CentralAdmin).GetAsync($"/api/v1/staff/reports/revenue-bookings?{Range}");
        var body = await Json(res);

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        body.GetProperty("scope").GetString().Should().Be("All locations");
        Minor(body, "gross").Should().Be(150000);
        Minor(body, "refunds").Should().Be(10000);
        Minor(body, "revenue").Should().Be(140000);
        body.GetProperty("bookings").GetInt32().Should().Be(2);
        var locations = body.GetProperty("byLocation").EnumerateArray().ToDictionary(r => r.GetProperty("label").GetString()!);
        Minor(locations["Plano"], "revenue").Should().Be(90000);
        Minor(locations["Austin"], "revenue").Should().Be(50000);
        locations.Values.Sum(r => Minor(r, "revenue")).Should().Be(Minor(body, "revenue"));
        var seasons = body.GetProperty("bySeason").EnumerateArray().ToDictionary(r => r.GetProperty("label").GetString()!);
        Minor(seasons["Fall 2026"], "revenue").Should().Be(90000);
        seasons["Winter 2026"].GetProperty("bookings").GetInt32().Should().Be(1);
        body.GetProperty("discounts")[0].GetProperty("name").GetString().Should().Be("Early bird");
        body.GetProperty("giftRedemptions")[0].GetProperty("redemptions").GetInt32().Should().Be(1);
        body.GetProperty("loyalty").GetProperty("earnedPoints").GetInt32().Should().Be(1500);
        body.GetProperty("loyalty").GetProperty("reversedPoints").GetInt32().Should().Be(150);
    }

    [Fact]
    public async Task RevenueBookings_ShouldFilterBySeasonAndRange()
    {
        var w = await Seed();
        using var _ = w.App;
        var central = Staff(w, StaffRole.CentralAdmin);

        var winter = await Json(await central.GetAsync($"/api/v1/staff/reports/revenue-bookings?{Range}&season=Winter"));
        var empty = await Json(await central.GetAsync("/api/v1/staff/reports/revenue-bookings?from=2025-01-01&to=2025-01-31"));

        Minor(winter, "revenue").Should().Be(50000);
        winter.GetProperty("discounts").GetArrayLength().Should().Be(0);
        empty.GetProperty("empty").GetBoolean().Should().BeTrue();
        empty.GetProperty("bookings").GetInt32().Should().Be(0);
    }

    [Fact]
    public async Task RevenueBookings_WhenLocationAdmin_ShouldSeeOnlyOwnLocation()
    {
        var w = await Seed();
        using var _ = w.App;
        var plano = Staff(w, StaffRole.LocationAdmin, w.Plano);

        var own = await Json(await plano.GetAsync($"/api/v1/staff/reports/revenue-bookings?{Range}"));
        var other = await plano.GetAsync($"/api/v1/staff/reports/revenue-bookings?{Range}&locationId={w.Austin.Id}");

        own.GetProperty("scope").GetString().Should().Be("Plano");
        Minor(own, "revenue").Should().Be(90000);
        own.GetProperty("byLocation").GetArrayLength().Should().Be(1);
        other.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task RevenueBookings_WhenRangeIsReversed_ShouldReturnValidationError()
    {
        var w = await Seed();
        using var _ = w.App;

        var res = await Staff(w, StaffRole.CentralAdmin).GetAsync("/api/v1/staff/reports/revenue-bookings?from=2026-12-31&to=2026-12-01");

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Json(res)).GetProperty("errors").GetProperty("to").GetString().Should().NotBeNullOrEmpty();
    }

    // ---- AC-097 ----
    [Fact]
    public async Task Packages_ShouldListPackagePartAndTierReconcilingToTheHeadline()
    {
        var w = await Seed();
        using var _ = w.App;
        var central = Staff(w, StaffRole.CentralAdmin);
        var headline = await Json(await central.GetAsync($"/api/v1/staff/reports/revenue-bookings?{Range}"));

        var byPackage = await Json(await central.GetAsync($"/api/v1/staff/reports/packages?groupBy=package&{Range}"));
        var byPart = await Json(await central.GetAsync($"/api/v1/staff/reports/packages?groupBy=part&{Range}"));
        var byTier = await Json(await central.GetAsync($"/api/v1/staff/reports/packages?groupBy=tier&{Range}"));

        var packages = byPackage.GetProperty("rows").EnumerateArray().ToDictionary(r => r.GetProperty("label").GetString()!);
        packages.Keys.Should().BeEquivalentTo("Fall Cozy Home", "Retired Winter Glow");
        Minor(packages["Fall Cozy Home"], "revenue").Should().Be(90000);
        packages["Fall Cozy Home"].GetProperty("bothBookings").GetInt32().Should().Be(1);
        Minor(packages["Fall Cozy Home"], "addOnRevenue").Should().Be(2500);
        Minor(packages["Fall Cozy Home"], "extraRoomRevenue").Should().Be(13000);
        packages["Retired Winter Glow"].GetProperty("interiorBookings").GetInt32().Should().Be(1);
        byPart.GetProperty("rows").EnumerateArray().Select(r => r.GetProperty("label").GetString()).Should().BeEquivalentTo("Both", "Interior");
        byTier.GetProperty("rows").EnumerateArray().Select(r => r.GetProperty("label").GetString()).Should().BeEquivalentTo("Signature", "Essential");
        foreach (var report in new[] { byPackage, byPart, byTier })
        {
            Minor(report.GetProperty("totals"), "revenue").Should().Be(Minor(headline, "revenue"));
            report.GetProperty("totals").GetProperty("bookings").GetInt32().Should().Be(headline.GetProperty("bookings").GetInt32());
            report.GetProperty("reconciles").GetBoolean().Should().BeTrue();
        }
    }

    [Fact]
    public async Task Packages_WhenGroupByUnknown_ShouldReturnValidationError()
    {
        var w = await Seed();
        using var _ = w.App;

        var res = await Staff(w, StaffRole.CentralAdmin).GetAsync($"/api/v1/staff/reports/packages?groupBy=colour&{Range}");

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Json(res)).GetProperty("errors").GetProperty("groupBy").GetString().Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task Packages_WhenLocationAdmin_ShouldSeeOnlyOwnLocationAndEmptyForNoSales()
    {
        var w = await Seed();
        using var _ = w.App;
        var austin = Staff(w, StaffRole.LocationAdmin, w.Austin);

        var own = await Json(await austin.GetAsync($"/api/v1/staff/reports/packages?{Range}"));
        var none = await Json(await austin.GetAsync("/api/v1/staff/reports/packages?from=2025-01-01&to=2025-01-31"));

        own.GetProperty("rows").EnumerateArray().Select(r => r.GetProperty("label").GetString()).Should().Equal("Retired Winter Glow");
        none.GetProperty("empty").GetBoolean().Should().BeTrue();
    }
}
