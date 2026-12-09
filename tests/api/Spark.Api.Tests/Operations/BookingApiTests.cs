using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Spark.Api.Tests.Health;
using Spark.Application.Identity;
using Spark.Domain.Authorization;
using Spark.Domain.Cart;
using Spark.Domain.Customers;
using Spark.Domain.Gifts;
using Spark.Domain.Identity;
using Spark.Domain.Locations;
using Spark.Domain.Operations;
using Spark.Domain.Orders;
using Spark.Domain.Payments;
using Spark.Infrastructure.Persistence;

namespace Spark.Api.Tests.Operations;

public class BookingApiTests
{
    private const string Password = "Correct-Horse-9";

    private static async Task<JsonElement> Json(HttpResponseMessage r) => JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;

    private static DateOnly ServiceDay => DateOnly.FromDateTime(DateTime.UtcNow).AddDays(10);

    private sealed record World(SparkApiFactory App, Location Plano, Location Austin, Guid AccountId, Guid OrderId, Guid LineId);

    private static SnapshotMoney M(long minor) => new(minor);

    private static string SnapshotJson(Guid lineId, string? recipient) => new OrderSnapshot(
        1, "pv_1", "USD",
        [new SnapshotLine(
            lineId, Guid.NewGuid(), "Fall Cozy Home", 7, "FALL", "Fall", 2026, "SIGNATURE", "BOTH", ["Interior"], "Fall Cozy Home (both parts)", ServiceDay, "Maple Lane", recipient,
            new SnapshotInterior(3, 3, ["Living room"], M(56000), 0, M(13000), [new SnapshotItem("Living room", "Mantel garland", "MG-1", 1, null)]),
            new SnapshotExterior(["Porch"], M(43000), []), [], M(100000), [], new SnapshotTax(M(8250), 8.25m, "TX"), M(108250))],
        M(100000), M(0), M(0), M(0), M(8250), M(108250), "ref").ToJson();

    /// <summary>Seeds two locations, a customer with a home in Plano and one confirmed order of that customer for ServiceDay.</summary>
    private static async Task<World> Seed(string? recipient = null, bool giftSent = false)
    {
        var app = new SparkApiFactory("InMemory", "operations-" + Guid.NewGuid());
        var plano = Location.Create("Plano", "America/Chicago", ["75074"], 2);
        var austin = Location.Create("Austin", "America/Chicago", ["78701"], 2);
        var client = app.CreateClient();
        var email = $"cust-{Guid.NewGuid():N}@example.com";
        (await client.PostAsJsonAsync("/api/v1/auth/register", new { email, password = Password, name = "Jordan Rivera" })).StatusCode.Should().Be(HttpStatusCode.Accepted);

        var lineId = Guid.NewGuid();
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
        var account = await db.Set<Account>().FirstAsync(a => a.NormalizedEmail == Account.Normalize(email));
        var now = DateTimeOffset.UtcNow;
        db.Set<Location>().AddRange(plano, austin);
        db.Set<CustomerHome>().Add(CustomerHome.Create(account.Id, "Maple Lane", "412 Maple St", "Plano", "TX", "75074", HomeType.SingleFamily, 2400, null, now));
        var session = PaymentSession.Create(Guid.NewGuid(), account.Id, Guid.NewGuid(), PayModes.Full, null, false, 1, 108250, 108250, "cs_" + Guid.NewGuid().ToString("N"),
            SnapshotJson(lineId, recipient), now.AddDays(-1), TimeSpan.FromMinutes(30));
        session.Confirm("evt_" + Guid.NewGuid().ToString("N"), null, now.AddDays(-1));
        db.Set<PaymentSession>().Add(session);
        if (giftSent)
        {
            var gift = Gift.Create(account.Id, lineId, "sam@example.com", "Sam", null, DateOnly.FromDateTime(DateTime.UtcNow), Guid.NewGuid(), "Fall Cozy Home", "Fall", 2026, "BOTH",
                null, 3, [], [], Array.Empty<CartAddOn>(), 0, now);
            gift.MarkPaid(now);
            gift.MarkSent(now);
            db.Set<Gift>().Add(gift);
        }
        await db.SaveChangesAsync();
        return new World(app, plano, austin, account.Id, session.Id, lineId);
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

    private static async Task<HttpClient> Customer(World w, string? email = null)
    {
        string address;
        using (var scope = w.App.Services.CreateScope())
            address = (await scope.ServiceProvider.GetRequiredService<SparkDbContext>().Set<Account>().FirstAsync(a => a.Id == w.AccountId)).Email;
        var c = w.App.CreateClient();
        var res = await c.PostAsJsonAsync("/api/v1/auth/signin", new { email = email ?? address, password = Password });
        if (res.StatusCode != HttpStatusCode.OK) return await VerifiedCustomer(w, c, address);
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await Json(res)).GetProperty("refreshToken").GetString());
        return c;
    }

    private static Task<HttpClient> VerifiedCustomer(World w, HttpClient c, string email) => throw new InvalidOperationException($"Customer {email} could not sign in.");

    // ---- auth floor ----
    [Fact]
    public async Task StaffEndpoints_WhenSignedOutOrCustomer_ShouldBeRefused()
    {
        var world = await Seed();
        using var _ = world.App;
        var anon = world.App.CreateClient();

        (await anon.GetAsync("/api/v1/staff/bookings")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await anon.PutAsJsonAsync("/api/v1/staff/capacity", new { })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await anon.PostAsJsonAsync($"/api/v1/staff/orders/{world.OrderId}/refund", new { })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // ---- AC-094 ----
    [Fact]
    public async Task Bookings_WhenCrewManager_ShouldMaskContactAndHideMoney()
    {
        var w = await Seed();
        using var _ = w.App;

        var crew = await Json(await Staff(w, StaffRole.LocationCrewManager).GetAsync("/api/v1/staff/bookings"));
        var admin = await Json(await Staff(w, StaffRole.LocationAdmin).GetAsync("/api/v1/staff/orders"));

        var row = crew.GetProperty("items").EnumerateArray().Should().ContainSingle().Subject;
        row.GetProperty("customer").GetProperty("name").GetString().Should().Be("Jordan Rivera");
        row.GetProperty("customer").GetProperty("masked").GetBoolean().Should().BeTrue();
        row.GetProperty("customer").GetProperty("email").GetString().Should().Contain("***");
        row.GetProperty("address").GetString().Should().Be("412 Maple St, Plano TX 75074");
        row.GetProperty("items")[0].GetString().Should().Contain("Mantel garland");
        row.GetProperty("total").ValueKind.Should().Be(JsonValueKind.Null);
        var a = admin.GetProperty("items")[0];
        a.GetProperty("customer").GetProperty("email").GetString().Should().Contain("@example.com").And.NotContain("***");
        a.GetProperty("total").GetProperty("minor").GetInt64().Should().Be(108250);
    }

    [Fact]
    public async Task Bookings_ShouldBeScopedToTheStaffLocation()
    {
        var w = await Seed();
        using var _ = w.App;
        var austinAdmin = Staff(w, StaffRole.LocationAdmin, w.Austin);

        (await Json(await austinAdmin.GetAsync("/api/v1/staff/bookings"))).GetProperty("items").GetArrayLength().Should().Be(0);
        (await austinAdmin.GetAsync($"/api/v1/staff/bookings?locationId={w.Plano.Id}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await austinAdmin.GetAsync($"/api/v1/staff/orders/{w.OrderId}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Json(await Staff(w, StaffRole.CentralAdmin).GetAsync("/api/v1/staff/bookings"))).GetProperty("items").GetArrayLength().Should().Be(1);
    }

    // ---- AC-091 ----
    [Fact]
    public async Task Status_WhenStaffSaves_ShouldShowInCustomerTracking()
    {
        var w = await Seed();
        using var _ = w.App;
        var customer = await Customer(w);

        var save = await Staff(w, StaffRole.LocationCrewManager).PostAsJsonAsync($"/api/v1/staff/orders/{w.OrderId}/status", new { status = "IN_PROGRESS", note = "Crew on site" });

        save.StatusCode.Should().Be(HttpStatusCode.OK);
        var t = await Json(await customer.GetAsync($"/api/v1/me/orders/{w.OrderId}/tracking"));
        t.GetProperty("status").GetString().Should().Be("IN_PROGRESS");
        t.GetProperty("label").GetString().Should().Be("In progress");
        t.GetProperty("note").GetString().Should().Be("Crew on site");
        (await Staff(w, StaffRole.LocationAdmin, w.Austin).PostAsJsonAsync($"/api/v1/staff/orders/{w.OrderId}/status", new { status = "COMPLETED" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Staff(w, StaffRole.LocationAdmin).PostAsJsonAsync($"/api/v1/staff/orders/{w.OrderId}/status", new { status = "bogus" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Tracking_WhenSignedOut_ShouldReturn401()
    {
        var w = await Seed();
        using var _ = w.App;

        (await w.App.CreateClient().GetAsync($"/api/v1/me/orders/{w.OrderId}/tracking")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // ---- AC-092 ----
    [Fact]
    public async Task Refund_WhenAdminOfLocation_ShouldRecordAndAppearInAuditLog()
    {
        var w = await Seed();
        using var _ = w.App;

        var res = await Staff(w, StaffRole.LocationAdmin).PostAsJsonAsync($"/api/v1/staff/orders/{w.OrderId}/refund", new { amountMinor = 43000, reason = "Customer unhappy" });

        res.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await Json(res);
        body.GetProperty("refunded").GetProperty("minor").GetInt64().Should().Be(43000);
        body.GetProperty("refundable").GetProperty("minor").GetInt64().Should().Be(108250 - 43000);
        using var scope = w.App.Services.CreateScope();
        (await scope.ServiceProvider.GetRequiredService<SparkDbContext>().Set<OrderRefund>().CountAsync()).Should().Be(1);
        var audit = await Json(await Staff(w, StaffRole.CentralAdmin).GetAsync("/api/v1/admin/audit?area=REFUND"));
        var entry = audit.GetProperty("entries").EnumerateArray().Should().ContainSingle().Subject;
        entry.GetProperty("action").GetString().Should().StartWith("Refund SP-");
        entry.GetProperty("actor").GetString().Should().Be("Maria Lopez");
        entry.GetProperty("after").GetString().Should().Be("$430.00: Customer unhappy");
    }

    [Fact]
    public async Task Refund_WhenCrewManagerOrOtherLocationAdmin_ShouldReturn403()
    {
        var w = await Seed();
        using var _ = w.App;
        var body = new { amountMinor = 1000, reason = "x" };

        (await Staff(w, StaffRole.LocationCrewManager).PostAsJsonAsync($"/api/v1/staff/orders/{w.OrderId}/refund", body)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Staff(w, StaffRole.LocationAdmin, w.Austin).PostAsJsonAsync($"/api/v1/staff/orders/{w.OrderId}/refund", body)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Staff(w, StaffRole.CentralAdmin).PostAsJsonAsync($"/api/v1/staff/orders/{w.OrderId}/refund", body)).StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Refund_WhenAmountTooHigh_ShouldReturn400()
    {
        var w = await Seed();
        using var _ = w.App;

        var res = await Staff(w, StaffRole.LocationAdmin).PostAsJsonAsync($"/api/v1/staff/orders/{w.OrderId}/refund", new { amountMinor = 999999, reason = "" });

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Json(res)).GetProperty("errors").TryGetProperty("amount", out var amt).Should().BeTrue(); amt.ValueKind.Should().NotBe(JsonValueKind.Null);
    }

    // ---- AC-093 ----
    [Fact]
    public async Task Refund_WhenGiftSent_ShouldReturn422GiftNonRefundableAndMoveNoMoney()
    {
        var w = await Seed("Sam", giftSent: true);
        using var _ = w.App;

        var res = await Staff(w, StaffRole.CentralAdmin).PostAsJsonAsync($"/api/v1/staff/orders/{w.OrderId}/refund", new { amountMinor = 1000, reason = "please" });

        res.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await Json(res)).GetProperty("code").GetString().Should().Be("GIFT_NON_REFUNDABLE");
        using var scope = w.App.Services.CreateScope();
        (await scope.ServiceProvider.GetRequiredService<SparkDbContext>().Set<OrderRefund>().CountAsync()).Should().Be(0);
        var detail = await Json(await Staff(w, StaffRole.CentralAdmin).GetAsync($"/api/v1/staff/orders/{w.OrderId}"));
        detail.GetProperty("giftSent").GetBoolean().Should().BeTrue();
    }

    // ---- AC-090 ----
    [Fact]
    public async Task Capacity_WhenStaffSetsIt_ShouldBlockBookingAndOfferOtherDates()
    {
        var w = await Seed();
        using var _ = w.App;
        var admin = Staff(w, StaffRole.LocationAdmin);
        var day = ServiceDay.ToString("yyyy-MM-dd");

        var put = await admin.PutAsJsonAsync("/api/v1/staff/capacity", new { locationId = w.Plano.Id, postalCode = "75074", date = day, capacity = 1 });
        var check = await w.App.CreateClient().GetAsync($"/api/v1/bookings/capacity-check?postalCode=75074&date={day}");

        put.StatusCode.Should().Be(HttpStatusCode.OK);
        var cell = (await Json(put)).GetProperty("rows")[0].GetProperty("cells")[0];
        cell.GetProperty("capacity").GetInt32().Should().Be(1);
        cell.GetProperty("full").GetBoolean().Should().BeTrue();
        check.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var body = await Json(check);
        body.GetProperty("code").GetString().Should().Be("CAPACITY_FULL");
        body.GetProperty("alternateDates").GetArrayLength().Should().Be(3);
        (await w.App.CreateClient().GetAsync($"/api/v1/bookings/capacity-check?postalCode=75074&date={ServiceDay.AddDays(1):yyyy-MM-dd}")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Capacity_WhenBelowBookingsOrOutOfScope_ShouldReturn409Or403()
    {
        var w = await Seed();
        using var _ = w.App;
        var day = ServiceDay.ToString("yyyy-MM-dd");

        var below = await Staff(w, StaffRole.LocationAdmin).PutAsJsonAsync("/api/v1/staff/capacity", new { locationId = w.Plano.Id, postalCode = "75074", date = day, capacity = 0 });
        var other = await Staff(w, StaffRole.LocationAdmin, w.Austin).PutAsJsonAsync("/api/v1/staff/capacity", new { locationId = w.Plano.Id, postalCode = "75074", date = day, capacity = 3 });
        var read = await Staff(w, StaffRole.LocationCrewManager).GetAsync($"/api/v1/staff/capacity?locationId={w.Plano.Id}&from={day}&days=2");

        below.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await Json(below)).GetProperty("code").GetString().Should().Be("CAPACITY_BELOW_BOOKED");
        other.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        read.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Json(read)).GetProperty("rows")[0].GetProperty("cells")[0].GetProperty("booked").GetInt32().Should().Be(1);
    }

    [Fact]
    public async Task CapacityCheck_WhenZipUnknownOrMissingDate_ShouldReturn404Or400()
    {
        var w = await Seed();
        using var _ = w.App;
        var c = w.App.CreateClient();

        (await c.GetAsync($"/api/v1/bookings/capacity-check?postalCode=99999&date={ServiceDay:yyyy-MM-dd}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await c.GetAsync("/api/v1/bookings/capacity-check?postalCode=75074")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task SpecialtyRequests_WhenStaffListsAndQuotes_ShouldBeScopedAndSaved()
    {
        var w = await Seed();
        using var _ = w.App;
        Guid requestId;
        using (var scope = w.App.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
            var home = await db.Set<CustomerHome>().FirstAsync();
            var line = Spark.Domain.Plans.PlanLine.Create(Guid.NewGuid(), w.AccountId, home.Id, "Fall", 2026, Guid.NewGuid(), "Fall Cozy Home", DateTimeOffset.UtcNow);
            var request = Spark.Domain.Plans.SpecialtyRequest.Create(w.AccountId, line.PlanId, line.Id, "Other", "12-ft entry tree and stair ribbon", true, DateTimeOffset.UtcNow);
            db.Set<Spark.Domain.Plans.PlanLine>().Add(line);
            db.Set<Spark.Domain.Plans.SpecialtyRequest>().Add(request);
            await db.SaveChangesAsync();
            requestId = request.Id;
        }
        var admin = Staff(w, StaffRole.LocationAdmin);

        var list = await Json(await admin.GetAsync("/api/v1/staff/specialty-requests"));
        var quote = await admin.PostAsJsonAsync($"/api/v1/staff/specialty-requests/{requestId}/quote", new { amountMinor = 34000 });

        list.GetProperty("items")[0].GetProperty("status").GetString().Should().Be("NEEDS_QUOTE");
        quote.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Json(quote)).GetProperty("status").GetString().Should().Be("QUOTED");
        (await Json(await Staff(w, StaffRole.LocationAdmin, w.Austin).GetAsync("/api/v1/staff/specialty-requests"))).GetProperty("items").GetArrayLength().Should().Be(0);
        (await Staff(w, StaffRole.LocationAdmin, w.Austin).PostAsJsonAsync($"/api/v1/staff/specialty-requests/{requestId}/quote", new { amountMinor = 100 })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
