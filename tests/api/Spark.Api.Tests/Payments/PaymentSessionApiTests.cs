using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Spark.Api.Tests.Health;
using Spark.Application.Checkout;
using Spark.Domain.AdminCatalog;
using Spark.Domain.Catalog;
using Spark.Domain.Locations;
using Spark.Domain.Packages;
using Spark.Domain.Payments;
using Spark.Infrastructure.Payments;
using Spark.Infrastructure.Persistence;

namespace Spark.Api.Tests.Payments;

public class PaymentSessionApiTests
{
    private const string Password = "Correct-Horse-9";
    private const string Secret = "test-webhook-secret";
    private const string SessionsUrl = "/api/v1/checkout/sessions";
    private const string WebhookUrl = "/api/v1/webhooks/payments";

    private sealed class StubTax : ITaxService
    {
        public Task<TaxResponse> CalculateAsync(TaxRequest request, CancellationToken ct = default) =>
            Task.FromResult(new TaxResponse(8250, 8.25m, "TX", [new TaxLineResult(request.Lines[0].LineId, 8250)], "ref-api"));
    }

    private sealed record World(Guid PackageId, Guid Signature, Guid Living);

    private static async Task<JsonElement> Json(HttpResponseMessage r) => JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;

    private static WebApplicationFactory<Program> NewApp(bool simulator = false) =>
        new SparkApiFactory("InMemory", "payments-" + Guid.NewGuid()).WithWebHostBuilder(b =>
        {
            b.UseSetting("Payments:WebhookSecret", Secret);
            if (simulator) b.UseSetting("Payments:Simulator:Enabled", "true");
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
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
        db.Set<Season>().Add(fall);
        db.Set<Tier>().Add(signature);
        db.Set<Package>().Add(p);
        db.Set<Location>().Add(Location.Create("Plano", "America/Chicago", ["75074"], 4));
        db.SaveChanges();
        return new World(p.Id, signature.Id, living);
    }

    /// <summary>Seeds a package, signs a customer in, fills the cart and validates the checkout. Returns the validation id.</summary>
    private static async Task<(HttpClient Client, WebApplicationFactory<Program> App, Guid ValidationId)> Ready(bool simulator = false)
    {
        var app = NewApp(simulator);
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
        return (c, app, (await Json(v)).GetProperty("validationId").GetGuid());
    }

    private static async Task<(Guid Id, string Url)> StartSession(HttpClient c, Guid validation, string mode = "FULL")
    {
        var res = await c.PostAsJsonAsync(SessionsUrl, new { validationId = validation, payMode = mode, autoRenewOptIn = false });
        res.StatusCode.Should().Be(HttpStatusCode.Created, await res.Content.ReadAsStringAsync());
        var j = await Json(res);
        return (j.GetProperty("session").GetProperty("id").GetGuid(), j.GetProperty("hostedUrl").GetString()!);
    }

    private static Task<HttpResponseMessage> Webhook(HttpClient c, Guid session, string eventId, string type, string? method = null, string? secret = Secret, object? extra = null)
    {
        var body = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["id"] = eventId, ["type"] = type, ["session"] = "cs_sim_" + session.ToString("N"), ["paymentMethod"] = method, ["extra"] = extra,
        });
        var req = new HttpRequestMessage(HttpMethod.Post, WebhookUrl) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        if (secret is not null) req.Headers.Add(SimulatedPaymentProvider.SignatureHeader, SimulatedPaymentProvider.Sign(secret, body));
        return c.SendAsync(req);
    }

    private static PaymentSession Row(WebApplicationFactory<Program> app, Guid id)
    {
        using var scope = app.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<SparkDbContext>().Set<PaymentSession>().AsNoTracking().Single(s => s.Id == id);
    }

    [Fact]
    public async Task CreateSession_WhenSignedOut_ShouldReturn401()
    {
        using var app = NewApp();

        (await app.CreateClient().PostAsJsonAsync(SessionsUrl, new { })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task CreateSession_WhenBodyInvalid_ShouldReturn400()
    {
        var (c, app, _) = await Ready();
        using var keep = app;

        var res = await c.PostAsJsonAsync(SessionsUrl, new { payMode = "BARTER" });

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Json(res)).GetProperty("errors").TryGetProperty("payMode", out _).Should().BeTrue();
    }

    // ---- AC-069, AC-071, AC-073 ----
    [Fact]
    public async Task PayInFull_WhenSignedWebhookConfirms_ShouldFinalizeOrderWithSnapshotAndEmptyCart()
    {
        var (c, app, validation) = await Ready();
        using var keep = app;
        var (id, url) = await StartSession(c, validation);
        url.Should().Be($"/pay/hosted?session={id}");
        (await Json(await c.GetAsync($"{SessionsUrl}/{id}"))).GetProperty("status").GetString().Should().Be("PENDING");

        var hook = await Webhook(c, id, "evt_1", "PAYMENT_SUCCEEDED");

        hook.StatusCode.Should().Be(HttpStatusCode.OK);
        var order = await Json(await c.GetAsync($"{SessionsUrl}/{id}"));
        order.GetProperty("status").GetString().Should().Be("CONFIRMED");
        order.GetProperty("orderNumber").GetString().Should().StartWith("SP-");
        order.GetProperty("receiptSent").GetBoolean().Should().BeTrue();
        order.GetProperty("bookingSummary")[0].GetProperty("text").GetString().Should().Contain("Fall Cozy Home");
        var line = order.GetProperty("snapshot").GetProperty("lines")[0];
        line.GetProperty("packageName").GetString().Should().Be("Fall Cozy Home");
        line.GetProperty("tier").GetString().Should().Be("Signature");
        line.GetProperty("interior").GetProperty("rooms").GetInt32().Should().Be(3);
        line.GetProperty("tax").GetProperty("amount").GetProperty("minor").GetInt64().Should().Be(8250);
        order.GetProperty("snapshot").GetProperty("total").GetProperty("minor").GetInt64().Should().Be(order.GetProperty("total").GetProperty("minor").GetInt64());
        var cart = await Json(await c.GetAsync("/api/v1/me/cart"));
        cart.GetProperty("groups").EnumerateArray().SelectMany(g => g.GetProperty("lines").EnumerateArray()).Should().BeEmpty();
    }

    [Fact]
    public async Task Webhook_WhenSignatureMissingOrWrong_ShouldReturn400AndChangeNothing()
    {
        var (c, app, validation) = await Ready();
        using var keep = app;
        var (id, _) = await StartSession(c, validation);

        (await Webhook(c, id, "evt_1", "PAYMENT_SUCCEEDED", secret: null)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Webhook(c, id, "evt_1", "PAYMENT_SUCCEEDED", secret: "wrong-secret")).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        Row(app, id).Status.Should().Be(PaymentStatus.Pending);
    }

    [Fact]
    public async Task Webhook_WhenDeliveredTwice_ShouldBeIdempotent()
    {
        var (c, app, validation) = await Ready();
        using var keep = app;
        var (id, _) = await StartSession(c, validation);

        (await Webhook(c, id, "evt_1", "PAYMENT_SUCCEEDED")).StatusCode.Should().Be(HttpStatusCode.OK);
        var number = Row(app, id).OrderNumber;
        var again = await Webhook(c, id, "evt_1", "PAYMENT_SUCCEEDED");

        again.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Json(again)).GetProperty("outcome").GetString().Should().Be("DUPLICATE");
        Row(app, id).OrderNumber.Should().Be(number);
    }

    // ---- AC-070 ----
    [Theory]
    [InlineData("PAYMENT_FAILED", "FAILED")]
    [InlineData("SESSION_CANCELLED", "ABANDONED")]
    public async Task Webhook_WhenPaymentFailsOrIsAbandoned_ShouldFinalizeNoOrderAndKeepCart(string type, string status)
    {
        var (c, app, validation) = await Ready();
        using var keep = app;
        var (id, _) = await StartSession(c, validation);

        (await Webhook(c, id, "evt_f", type)).StatusCode.Should().Be(HttpStatusCode.OK);

        var order = await Json(await c.GetAsync($"{SessionsUrl}/{id}"));
        order.GetProperty("status").GetString().Should().Be(status);
        order.GetProperty("orderNumber").ValueKind.Should().Be(JsonValueKind.Null);
        order.GetProperty("holdReleased").GetBoolean().Should().BeTrue();
        order.GetProperty("snapshot").ValueKind.Should().Be(JsonValueKind.Null);
        var cart = await Json(await c.GetAsync("/api/v1/me/cart"));
        cart.GetProperty("groups").EnumerateArray().SelectMany(g => g.GetProperty("lines").EnumerateArray()).Should().HaveCount(1);
    }

    // ---- AC-072 ----
    [Fact]
    public async Task Installments_WhenFirstPaymentConfirms_ShouldStoreProviderTokenOnly()
    {
        var (c, app, validation) = await Ready();
        using var keep = app;
        var (id, _) = await StartSession(c, validation, "INSTALLMENTS");

        (await Webhook(c, id, "evt_1", "PAYMENT_SUCCEEDED", method: "pm_sim_abc12345")).StatusCode.Should().Be(HttpStatusCode.OK);

        var row = Row(app, id);
        row.Status.Should().Be(PaymentStatus.Confirmed);
        row.PaymentMethodToken.Should().Be("pm_sim_abc12345");
        var body = await c.GetStringAsync($"{SessionsUrl}/{id}");
        body.Should().NotContain("pm_sim_abc12345");
        JsonDocument.Parse(body).RootElement.GetProperty("paymentMethodSaved").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task Installments_WhenTokenLooksLikeACardNumber_ShouldRejectAndNotStoreIt()
    {
        var (c, app, validation) = await Ready();
        using var keep = app;
        var (id, _) = await StartSession(c, validation, "INSTALLMENTS");

        var res = await Webhook(c, id, "evt_1", "PAYMENT_SUCCEEDED", method: "4242424242424242");

        res.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        var row = Row(app, id);
        row.Status.Should().Be(PaymentStatus.Pending);
        row.PaymentMethodToken.Should().BeNull();
    }

    // ---- AC-071 ----
    [Fact]
    public async Task Checkout_ShouldNeverStoreOrReturnCardDetails()
    {
        var (c, app, validation) = await Ready();
        using var keep = app;
        var res = await c.PostAsJsonAsync(SessionsUrl, new { validationId = validation, payMode = "FULL", cardNumber = "4242424242424242", cvc = "123" });
        var id = (await Json(res)).GetProperty("session").GetProperty("id").GetGuid();
        await Webhook(c, id, "evt_1", "PAYMENT_SUCCEEDED", extra: new { cardNumber = "4242424242424242", cvc = "123" });

        var stored = JsonSerializer.Serialize(Row(app, id));
        var shown = await c.GetStringAsync($"{SessionsUrl}/{id}");

        foreach (var text in new[] { stored, shown, await res.Content.ReadAsStringAsync() })
        {
            text.Should().NotContain("4242424242424242").And.NotContainEquivalentOf("\"cvc\"");
        }
        typeof(PaymentSession).GetProperties().Select(p => p.Name.ToLowerInvariant()).Should().NotContain(n => n.Contains("card") || n.Contains("cvc") || n.Contains("cvv") || n.Contains("pan"));
    }

    // ---- AC-074 ----
    [Fact]
    public async Task ConfirmedOrder_WhenPackageIsLaterRetiredAndEdited_ShouldShowOriginalSnapshot()
    {
        var (c, app, validation) = await Ready();
        using var keep = app;
        var (id, _) = await StartSession(c, validation);
        await Webhook(c, id, "evt_1", "PAYMENT_SUCCEEDED");
        var before = await c.GetStringAsync($"{SessionsUrl}/{id}");

        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
            var p = await db.Set<Package>().FirstAsync();
            p.UpdateBasics("Renamed After Sale", "Fall", 4, 6, p.SeasonWindowId, "changed", null, null);
            p.Retire();
            await db.SaveChangesAsync();
        }

        var after = await c.GetStringAsync($"{SessionsUrl}/{id}");
        JsonDocument.Parse(after).RootElement.GetProperty("snapshot").GetRawText()
            .Should().Be(JsonDocument.Parse(before).RootElement.GetProperty("snapshot").GetRawText());
        after.Should().Contain("Fall Cozy Home").And.NotContain("Renamed After Sale");
    }

    [Fact]
    public async Task Snapshot_ShouldHaveNoUpdatePathInThePersistenceLayer()
    {
        var (c, app, validation) = await Ready();
        using var keep = app;
        var (id, _) = await StartSession(c, validation);

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
        var s = await db.Set<PaymentSession>().SingleAsync(x => x.Id == id);
        db.Entry(s).Property(x => x.SnapshotJson).CurrentValue = "{}";

        var act = () => db.SaveChangesAsync();

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    // ---- simulator (provider page stand-in) ----
    [Fact]
    public async Task Simulate_WhenDisabled_ShouldReturn404()
    {
        var (c, app, validation) = await Ready(simulator: false);
        using var keep = app;
        var (id, _) = await StartSession(c, validation);

        (await c.PostAsJsonAsync($"{SessionsUrl}/{id}/simulate", new { outcome = "succeeded" })).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Simulate_WhenEnabled_ShouldDriveTheSignedWebhookPath()
    {
        var (c, app, validation) = await Ready(simulator: true);
        using var keep = app;
        var (id, _) = await StartSession(c, validation);

        var res = await c.PostAsJsonAsync($"{SessionsUrl}/{id}/simulate", new { outcome = "succeeded" });

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Json(res)).GetProperty("status").GetString().Should().Be("CONFIRMED");
    }

    [Fact]
    public async Task Get_WhenAnotherCustomerAsks_ShouldReturn404()
    {
        var (c, app, validation) = await Ready();
        using var keep = app;
        var (id, _) = await StartSession(c, validation);
        var other = await Customer(app);

        (await other.GetAsync($"{SessionsUrl}/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
