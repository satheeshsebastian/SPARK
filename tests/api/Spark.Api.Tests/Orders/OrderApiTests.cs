using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Spark.Api.Tests.Health;
using Spark.Application.Checkout;
using Spark.Application.Orders;
using Spark.Domain.AdminCatalog;
using Spark.Domain.Catalog;
using Spark.Domain.Locations;
using Spark.Domain.Orders;
using Spark.Domain.Packages;
using Spark.Domain.Payments;
using Spark.Infrastructure.Persistence;

namespace Spark.Api.Tests.Orders;

public class OrderApiTests
{
    private const string Password = "Correct-Horse-9";
    private const string Secret = "test-webhook-secret";

    private sealed class StubTax : ITaxService
    {
        public Task<TaxResponse> CalculateAsync(TaxRequest request, CancellationToken ct = default) =>
            Task.FromResult(new TaxResponse(8250, 8.25m, "TX", [new TaxLineResult(request.Lines[0].LineId, 8250)], "ref-api"));
    }

    private static async Task<JsonElement> Json(HttpResponseMessage r) => JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;

    private static WebApplicationFactory<Program> NewApp() =>
        new SparkApiFactory("InMemory", "orders-" + Guid.NewGuid()).WithWebHostBuilder(b =>
        {
            b.UseSetting("Payments:WebhookSecret", Secret);
            b.UseSetting("Payments:Simulator:Enabled", "true");
            b.ConfigureServices(s => s.AddSingleton<ITaxService>(new StubTax()));
        });

    private static async Task<HttpClient> Customer(WebApplicationFactory<Program> f)
    {
        var c = f.CreateClient();
        var email = $"api-{Guid.NewGuid():N}@example.com";
        (await c.PostAsJsonAsync("/api/v1/auth/register", new { email, password = Password, name = "Jordan Rivera" })).StatusCode.Should().Be(HttpStatusCode.Accepted);
        var res = await c.PostAsJsonAsync("/api/v1/auth/signin", new { email, password = Password });
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await Json(res)).GetProperty("refreshToken").GetString());
        return c;
    }

    private sealed record World(Guid PackageId, Guid Signature, Guid Living, Guid LocationId);

    private static World Seed(WebApplicationFactory<Program> app)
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
        var location = Location.Create("Plano", "America/Chicago", ["75074"], 4);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
        db.Set<Season>().Add(fall);
        db.Set<Tier>().Add(signature);
        db.Set<Package>().Add(p);
        db.Set<Location>().Add(location);
        db.SaveChanges();
        return new World(p.Id, signature.Id, living, location.Id);
    }

    /// <summary>Seeds a package, signs a customer in, buys it through the simulated hosted payment and returns the order (payment session) id.</summary>
    private static async Task<(HttpClient Client, WebApplicationFactory<Program> App, Guid OrderId, World World)> Ordered()
    {
        var app = NewApp();
        var w = Seed(app);
        var c = await Customer(app);
        var home = await c.PostAsJsonAsync("/api/v1/me/homes", new
        {
            nickname = "Maple Lane", street = "412 Maple St", city = "Plano", state = "TX", zip = "75074", country = "US", homeType = "single-family", sizeSqFt = 2400,
        });
        var homeId = (await Json(home)).GetProperty("id").GetGuid();
        (await c.PostAsJsonAsync("/api/v1/me/cart/lines", new
        {
            packageId = w.PackageId, scope = "BOTH", tierId = w.Signature, rooms = 3, roomTypes = new[] { w.Living, w.Living, w.Living },
            areas = Array.Empty<Guid>(), addOns = Array.Empty<object>(), homeId,
        })).StatusCode.Should().Be(HttpStatusCode.Created);
        var v = await c.PostAsJsonAsync("/api/v1/checkout/validate", new { });
        v.StatusCode.Should().Be(HttpStatusCode.OK);
        var validation = (await Json(v)).GetProperty("validationId").GetGuid();
        var s = await c.PostAsJsonAsync("/api/v1/checkout/sessions", new { validationId = validation, payMode = "FULL", autoRenewOptIn = false });
        s.StatusCode.Should().Be(HttpStatusCode.Created);
        var id = (await Json(s)).GetProperty("session").GetProperty("id").GetGuid();
        (await c.PostAsJsonAsync($"/api/v1/checkout/sessions/{id}/simulate", new { outcome = "succeeded" })).StatusCode.Should().Be(HttpStatusCode.OK);
        return (c, app, id, w);
    }

    [Fact]
    public async Task Orders_WhenSignedOut_ShouldReturn401()
    {
        using var app = NewApp();
        var c = app.CreateClient();

        (await c.GetAsync("/api/v1/me/orders")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await c.GetAsync($"/api/v1/me/orders/{Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await c.PostAsJsonAsync($"/api/v1/me/orders/{Guid.NewGuid()}/change-requests", new { type = "CHANGE", reason = "x" })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // ---- AC-077 ----
    [Fact]
    public async Task List_WhenCustomerHasNoOrders_ShouldBeEmpty()
    {
        using var app = NewApp();
        var c = await Customer(app);

        var res = await c.GetAsync("/api/v1/me/orders");

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Json(res)).GetProperty("items").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task List_WhenOrderPaid_ShouldShowStatusAndBookingSummary()
    {
        var (c, app, orderId, _) = await Ordered();
        using var keep = app;

        var res = await c.GetAsync("/api/v1/me/orders");

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var item = (await Json(res)).GetProperty("items").EnumerateArray().Single();
        item.GetProperty("id").GetGuid().Should().Be(orderId);
        item.GetProperty("orderNumber").GetString().Should().StartWith("SP-");
        item.GetProperty("status").GetString().Should().Be("CONFIRMED");
        item.GetProperty("bookingSummary").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task List_WhenAnotherCustomerHasOrders_ShouldNotShowThem()
    {
        var (_, app, orderId, _) = await Ordered();
        using var keep = app;
        var other = await Customer(app);

        (await Json(await other.GetAsync("/api/v1/me/orders"))).GetProperty("items").GetArrayLength().Should().Be(0);
        (await other.GetAsync($"/api/v1/me/orders/{orderId}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ---- AC-078 ----
    [Fact]
    public async Task Detail_WhenOwnOrder_ShouldReturnSnapshotAsPurchased()
    {
        var (c, app, orderId, _) = await Ordered();
        using var keep = app;

        var res = await c.GetAsync($"/api/v1/me/orders/{orderId}");

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var j = await Json(res);
        var line = j.GetProperty("snapshot").GetProperty("lines").EnumerateArray().Single();
        line.GetProperty("packageName").GetString().Should().Be("Fall Cozy Home");
        line.GetProperty("tier").GetString().Should().Be("Signature");
        line.GetProperty("interior").GetProperty("rooms").GetInt32().Should().Be(3);
        line.GetProperty("exterior").GetProperty("base").GetProperty("minor").GetInt64().Should().Be(43000);
        j.GetProperty("total").GetProperty("minor").GetInt64().Should().BeGreaterThan(0);
        j.GetProperty("requests").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Detail_WhenPackageEditedAfterPurchase_ShouldKeepSnapshotUnchanged()
    {
        var (c, app, orderId, w) = await Ordered();
        using var keep = app;
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
            var p = await db.Set<Package>().SingleAsync(x => x.Id == w.PackageId);
            p.UpdateBasics("Fall Cozy Home RENAMED", p.Collection, p.DefaultRooms, p.MaxRooms, p.SeasonWindowId, "Cozy", "https://cdn.example.com/p.jpg", "Porch");
            await db.SaveChangesAsync();
        }

        var j = await Json(await c.GetAsync($"/api/v1/me/orders/{orderId}"));

        j.GetProperty("snapshot").GetProperty("lines").EnumerateArray().Single().GetProperty("packageName").GetString().Should().Be("Fall Cozy Home");
    }

    // ---- AC-079 ----
    [Fact]
    public async Task ChangeRequest_WhenValid_ShouldCreateOpenRequestQueueItAtLocationAndLeaveOrderUnchanged()
    {
        var (c, app, orderId, w) = await Ordered();
        using var keep = app;

        var res = await c.PostAsJsonAsync($"/api/v1/me/orders/{orderId}/change-requests", new { type = "CHANGE", reason = "Can we move the install to Dec 16?", requestedDate = "2026-12-16" });

        res.StatusCode.Should().Be(HttpStatusCode.Created);
        var j = await Json(res);
        j.GetProperty("message").GetString().Should().Contain("staff review");
        var req = j.GetProperty("request");
        req.GetProperty("status").GetString().Should().Be("OPEN");
        req.GetProperty("number").GetString().Should().StartWith("CR-");
        req.GetProperty("locationId").GetGuid().Should().Be(w.LocationId);
        req.GetProperty("locationName").GetString().Should().Be("Plano");

        using var scope = app.Services.CreateScope();
        var svc = scope.ServiceProvider.GetRequiredService<IOrderService>();
        (await svc.ListOpenForLocationsAsync([w.LocationId])).Should().ContainSingle().Which.OrderId.Should().Be(orderId);
        (await svc.ListOpenForLocationsAsync([Guid.NewGuid()])).Should().BeEmpty();
        var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
        (await db.Set<PaymentSession>().AsNoTracking().SingleAsync(s => s.Id == orderId)).Status.Should().Be(PaymentStatus.Confirmed);

        var list = await Json(await c.GetAsync("/api/v1/me/orders"));
        list.GetProperty("items").EnumerateArray().Single().GetProperty("status").GetString().Should().Be("CHANGE_REQUESTED");
        (await Json(await c.GetAsync($"/api/v1/me/orders/{orderId}"))).GetProperty("requests").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task ChangeRequest_WhenReasonMissingOrTypeInvalid_ShouldReturn400()
    {
        var (c, app, orderId, _) = await Ordered();
        using var keep = app;
        var url = $"/api/v1/me/orders/{orderId}/change-requests";

        var noReason = await c.PostAsJsonAsync(url, new { type = "CHANGE", reason = "" });
        var badType = await c.PostAsJsonAsync(url, new { type = "REFUND", reason = "x" });

        noReason.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Json(noReason)).GetProperty("errors").TryGetProperty("reason", out _).Should().BeTrue();
        badType.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ChangeRequest_WhenOrderBelongsToSomeoneElse_ShouldReturn404()
    {
        var (_, app, orderId, _) = await Ordered();
        using var keep = app;
        var other = await Customer(app);

        var res = await other.PostAsJsonAsync($"/api/v1/me/orders/{orderId}/change-requests", new { type = "CANCEL", reason = "x" });

        res.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
