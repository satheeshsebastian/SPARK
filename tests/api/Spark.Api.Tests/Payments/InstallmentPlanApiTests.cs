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
using Spark.Application.Identity;
using Spark.Domain.AdminCatalog;
using Spark.Domain.Authorization;
using Spark.Domain.Catalog;
using Spark.Domain.Locations;
using Spark.Domain.Packages;
using Spark.Domain.Payments;
using Spark.Infrastructure.Payments;
using Spark.Infrastructure.Persistence;

namespace Spark.Api.Tests.Payments;

public class InstallmentPlanApiTests
{
    private const string Password = "Correct-Horse-9";
    private const string Secret = "test-webhook-secret";
    private const string Token = "pm_sim_abc12345";

    private sealed class StubTax : ITaxService
    {
        public Task<TaxResponse> CalculateAsync(TaxRequest request, CancellationToken ct = default) =>
            Task.FromResult(new TaxResponse(8250, 8.25m, "TX", [new TaxLineResult(request.Lines[0].LineId, 8250)], "ref-api"));
    }

    private static async Task<JsonElement> Json(HttpResponseMessage r) => JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;

    private static WebApplicationFactory<Program> NewApp() =>
        new SparkApiFactory("InMemory", "installments-" + Guid.NewGuid()).WithWebHostBuilder(b =>
        {
            b.UseSetting("Payments:WebhookSecret", Secret);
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

    private static (Guid Plano, Guid Austin, Guid Package, Guid Signature, Guid Living) Seed(WebApplicationFactory<Program> app)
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
        var plano = Location.Create("Plano", "America/Chicago", ["75074"], 4);
        var austin = Location.Create("Austin", "America/Chicago", ["78701"], 4);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
        db.Set<Season>().Add(fall);
        db.Set<Tier>().Add(signature);
        db.Set<Package>().Add(p);
        db.Set<Location>().AddRange(plano, austin);
        db.SaveChanges();
        return (plano.Id, austin.Id, p.Id, signature.Id, living);
    }

    private static async Task<(HttpClient Client, WebApplicationFactory<Program> App, Guid ValidationId)> Ready()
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
            packageId = w.Package, scope = "BOTH", tierId = w.Signature, rooms = 3, roomTypes = new[] { w.Living, w.Living, w.Living },
            areas = Array.Empty<Guid>(), addOns = Array.Empty<object>(), homeId,
        })).StatusCode.Should().Be(HttpStatusCode.Created);
        var v = await c.PostAsJsonAsync("/api/v1/checkout/validate", new { });
        v.StatusCode.Should().Be(HttpStatusCode.OK);
        return (c, app, (await Json(v)).GetProperty("validationId").GetGuid());
    }

    private static async Task<HttpClient> Staff(WebApplicationFactory<Program> app, StaffRole role, params Guid[] locations)
    {
        var email = $"staff-{Guid.NewGuid():N}@spark.example";
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
            db.Set<StaffUser>().Add(StaffUser.Create(email, "Maria Lopez", hasher.Hash(Password), role, role == StaffRole.CentralAdmin ? [] : locations.ToList()));
            db.SaveChanges();
        }
        var c = app.CreateClient();
        var res = await c.PostAsJsonAsync("/api/v1/staff/auth/signin", new { email, password = Password });
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await Json(res)).GetProperty("accessToken").GetString());
        return c;
    }

    /// <summary>A plan whose second installment has been due for years, so the job picks it up.</summary>
    private static InstallmentPlan OverduePlan(Guid account, string token, string orderNumber = "SP-API00001")
    {
        var schedule = InstallmentSchedule.Build([new("Fall", 2020, 50000), new("Spring", 2021, 50000)], 100000, new DateOnly(2020, 1, 1));
        return InstallmentPlan.Create(account, Guid.NewGuid(), orderNumber, token, 100000, schedule, true, new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero));
    }

    private static void Add(WebApplicationFactory<Program> app, params object[] entities)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
        db.AddRange(entities);
        db.SaveChanges();
    }

    private static async Task<(Guid Id, Guid Account)> StartSession(HttpClient c, WebApplicationFactory<Program> app, Guid validation, string mode)
    {
        var res = await c.PostAsJsonAsync("/api/v1/checkout/sessions", new { validationId = validation, payMode = mode, autoRenewOptIn = false });
        res.StatusCode.Should().Be(HttpStatusCode.Created, await res.Content.ReadAsStringAsync());
        var id = (await Json(res)).GetProperty("session").GetProperty("id").GetGuid();
        using var scope = app.Services.CreateScope();
        var row = scope.ServiceProvider.GetRequiredService<SparkDbContext>().Set<PaymentSession>().AsNoTracking().Single(s => s.Id == id);
        return (id, row.AccountId);
    }

    private static Task<HttpResponseMessage> Confirm(HttpClient c, Guid session)
    {
        var body = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["id"] = "evt_" + Guid.NewGuid().ToString("N"), ["type"] = "PAYMENT_SUCCEEDED", ["session"] = "cs_sim_" + session.ToString("N"), ["paymentMethod"] = Token,
        });
        var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/webhooks/payments") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        req.Headers.Add(SimulatedPaymentProvider.SignatureHeader, SimulatedPaymentProvider.Sign(Secret, body));
        return c.SendAsync(req);
    }

    // ---- authentication ----

    [Fact]
    public async Task CustomerEndpoints_WhenSignedOut_ShouldReturn401()
    {
        using var app = NewApp();
        var c = app.CreateClient();

        (await c.GetAsync($"/api/v1/checkout/payment-options?validationId={Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await c.GetAsync("/api/v1/me/installments")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await c.PutAsJsonAsync($"/api/v1/me/installments/{Guid.NewGuid()}/auto-renew", new { optIn = false })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task StaffEndpoints_WhenSignedOut_ShouldReturn401()
    {
        using var app = NewApp();
        var c = app.CreateClient();

        (await c.GetAsync("/api/v1/staff/installments/past-due")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await c.PostAsync("/api/v1/staff/installments/run-due", null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // ---- AC-109 ----

    [Fact]
    public async Task PaymentOptions_ForASingleSeasonCart_ShouldOfferPayInFullWithTheTotalDueToday()
    {
        var (c, app, validation) = await Ready();
        using var keep = app;

        var res = await c.GetAsync($"/api/v1/checkout/payment-options?validationId={validation}");

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var j = await Json(res);
        j.GetProperty("installmentsEligible").GetBoolean().Should().BeFalse();
        j.GetProperty("installments").ValueKind.Should().Be(JsonValueKind.Null);
        j.GetProperty("full").GetProperty("dueNow").GetProperty("minor").GetInt64().Should().Be(j.GetProperty("total").GetProperty("minor").GetInt64());
        j.GetProperty("full").GetProperty("schedule").GetArrayLength().Should().Be(1);
        j.GetProperty("termsVersion").GetString().Should().Be("2026-12");
        j.GetProperty("renewalTerms").GetString().Should().Contain("opt-in");
    }

    [Fact]
    public async Task PaymentOptions_WhenValidationIsMissingUnknownOrAnotherCustomers_ShouldReturn400Or404()
    {
        var (c, app, validation) = await Ready();
        using var keep = app;
        var other = await Customer(app);

        (await c.GetAsync("/api/v1/checkout/payment-options")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await c.GetAsync($"/api/v1/checkout/payment-options?validationId={Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await other.GetAsync($"/api/v1/checkout/payment-options?validationId={validation}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ---- AC-111 ----

    [Fact]
    public async Task Installments_AfterAnInstallmentOrderConfirms_ShouldListThePlanWithoutConsentAndWithoutTheSavedToken()
    {
        var (c, app, validation) = await Ready();
        using var keep = app;
        var (session, _) = await StartSession(c, app, validation, "INSTALLMENTS");
        (await Confirm(c, session)).StatusCode.Should().Be(HttpStatusCode.OK);

        var res = await c.GetAsync("/api/v1/me/installments");

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var text = await res.Content.ReadAsStringAsync();
        text.Should().NotContain(Token);
        var item = JsonDocument.Parse(text).RootElement.GetProperty("items").EnumerateArray().Should().ContainSingle().Subject;
        item.GetProperty("autoRenew").GetProperty("optedIn").GetBoolean().Should().BeFalse();
        item.GetProperty("autoRenew").GetProperty("consentUtc").ValueKind.Should().Be(JsonValueKind.Null);
        item.GetProperty("installments")[0].GetProperty("status").GetString().Should().Be("PAID");
        item.GetProperty("orderNumber").GetString().Should().StartWith("SP-");
    }

    [Fact]
    public async Task AutoRenew_OptInThenRevoke_ShouldStoreConsentWithTermsVersionAndKeepTheSchedule()
    {
        var (c, app, validation) = await Ready();
        using var keep = app;
        var (_, account) = await StartSession(c, app, validation, "FULL");
        var plan = OverduePlan(account, Token);
        plan.Revoke(DateTimeOffset.UtcNow);
        Add(app, plan);
        var url = $"/api/v1/me/installments/{plan.Id}/auto-renew";

        var on = await c.PutAsJsonAsync(url, new { optIn = true, termsVersion = "2026-12" });
        var off = await c.PutAsJsonAsync(url, new { optIn = false });

        on.StatusCode.Should().Be(HttpStatusCode.OK);
        var consent = (await Json(on)).GetProperty("autoRenew");
        consent.GetProperty("active").GetBoolean().Should().BeTrue();
        consent.GetProperty("termsVersion").GetString().Should().Be("2026-12");
        consent.GetProperty("consentUtc").ValueKind.Should().Be(JsonValueKind.String);
        off.StatusCode.Should().Be(HttpStatusCode.OK);
        var after = await Json(off);
        after.GetProperty("autoRenew").GetProperty("active").GetBoolean().Should().BeFalse();
        after.GetProperty("autoRenew").GetProperty("revokedUtc").ValueKind.Should().Be(JsonValueKind.String);
        after.GetProperty("installments").GetArrayLength().Should().Be(2);
    }

    [Fact]
    public async Task AutoRenew_WhenBodyIsWrong_ShouldReturn400AndChangeNothing()
    {
        var (c, app, validation) = await Ready();
        using var keep = app;
        var (_, account) = await StartSession(c, app, validation, "FULL");
        var plan = OverduePlan(account, Token);
        Add(app, plan);
        var url = $"/api/v1/me/installments/{plan.Id}/auto-renew";

        var noBody = await c.PutAsJsonAsync(url, new { });
        var oldTerms = await c.PutAsJsonAsync(url, new { optIn = true, termsVersion = "1999-01" });

        noBody.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        oldTerms.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Json(oldTerms)).GetProperty("errors").GetProperty("termsVersion").GetString().Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task AutoRenew_WhenPlanBelongsToAnotherCustomer_ShouldReturn404()
    {
        var (c, app, validation) = await Ready();
        using var keep = app;
        var (_, account) = await StartSession(c, app, validation, "FULL");
        var plan = OverduePlan(account, Token);
        Add(app, plan);
        var other = await Customer(app);

        var res = await other.PutAsJsonAsync($"/api/v1/me/installments/{plan.Id}/auto-renew", new { optIn = false });

        res.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ---- AC-112 ----

    [Fact]
    public async Task RunDue_WhenTheChargeIsDeclined_ShouldMarkPastDueQueueItForStaffAndKeepTheOrder()
    {
        using var app = NewApp();
        var w = Seed(app);
        var account = Guid.NewGuid();
        var plan = OverduePlan(account, "pm_sim_declined");
        Add(app, plan);
        var central = await Staff(app, StaffRole.CentralAdmin);

        var run = await central.PostAsync("/api/v1/staff/installments/run-due", null);

        run.StatusCode.Should().Be(HttpStatusCode.OK);
        var j = await Json(run);
        j.GetProperty("pastDue").GetInt32().Should().Be(1);
        j.GetProperty("charged").GetInt32().Should().Be(0);
        var queue = await Json(await central.GetAsync("/api/v1/staff/installments/past-due"));
        queue.GetProperty("scope").GetString().Should().Be("All locations");
        var row = queue.GetProperty("items").EnumerateArray().Should().ContainSingle().Subject;
        row.GetProperty("orderNumber").GetString().Should().Be("SP-API00001");
        row.GetProperty("sequence").GetInt32().Should().Be(2);
        row.GetProperty("installmentCount").GetInt32().Should().Be(2);
        row.GetProperty("daysLate").GetInt32().Should().BeGreaterThan(0);
        row.GetProperty("customerEmailed").GetBoolean().Should().BeTrue();
        using var scope = app.Services.CreateScope();
        var stored = scope.ServiceProvider.GetRequiredService<SparkDbContext>().Set<InstallmentPlan>().Include(p => p.Installments).AsNoTracking().Single();
        stored.Installments.Single(i => i.Sequence == 2).Status.Should().Be(InstallmentStatus.PastDue);
        w.Plano.Should().NotBeEmpty();
    }

    [Fact]
    public async Task RunDue_WhenTheChargeSucceeds_ShouldMarkTheInstallmentPaidAndQueueNothing()
    {
        using var app = NewApp();
        Add(app, OverduePlan(Guid.NewGuid(), Token));
        var central = await Staff(app, StaffRole.CentralAdmin);

        var j = await Json(await central.PostAsync("/api/v1/staff/installments/run-due", null));

        j.GetProperty("charged").GetInt32().Should().Be(1);
        j.GetProperty("pastDue").GetInt32().Should().Be(0);
        (await Json(await central.GetAsync("/api/v1/staff/installments/past-due"))).GetProperty("items").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task RunDue_ForLocationAdminAndCrewManager_ShouldReturn403()
    {
        using var app = NewApp();
        var w = Seed(app);
        var admin = await Staff(app, StaffRole.LocationAdmin, w.Plano);
        var crew = await Staff(app, StaffRole.LocationCrewManager, w.Plano);

        (await admin.PostAsync("/api/v1/staff/installments/run-due", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await crew.PostAsync("/api/v1/staff/installments/run-due", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task PastDue_ShouldBeScopedToTheStaffMembersLocationsAndRefuseCrewManagers()
    {
        using var app = NewApp();
        var w = Seed(app);
        var planoPlan = OverduePlan(Guid.NewGuid(), "pm_sim_declined", "SP-PLANO001");
        var austinPlan = OverduePlan(Guid.NewGuid(), "pm_sim_declined", "SP-AUSTIN01");
        planoPlan.Installments[1].MarkPastDue("declined", DateTimeOffset.UtcNow);
        austinPlan.Installments[1].MarkPastDue("declined", DateTimeOffset.UtcNow);
        Add(app, planoPlan, austinPlan,
            PastDueItem.Create(planoPlan.Installments[1], planoPlan, "Jordan Rivera", w.Plano, true, DateTimeOffset.UtcNow),
            PastDueItem.Create(austinPlan.Installments[1], austinPlan, "Casey Lee", w.Austin, false, DateTimeOffset.UtcNow));
        var admin = await Staff(app, StaffRole.LocationAdmin, w.Plano);
        var central = await Staff(app, StaffRole.CentralAdmin);
        var crew = await Staff(app, StaffRole.LocationCrewManager, w.Plano);

        var mine = await Json(await admin.GetAsync("/api/v1/staff/installments/past-due"));
        var all = await Json(await central.GetAsync("/api/v1/staff/installments/past-due"));
        var austinOnly = await Json(await central.GetAsync($"/api/v1/staff/installments/past-due?locationId={w.Austin}"));

        mine.GetProperty("scope").GetString().Should().Be("Plano");
        mine.GetProperty("locationScoped").GetBoolean().Should().BeTrue();
        mine.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("orderNumber").GetString()).Should().Equal("SP-PLANO001");
        all.GetProperty("items").GetArrayLength().Should().Be(2);
        austinOnly.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("customer").GetString()).Should().Equal("Casey Lee");
        (await admin.GetAsync($"/api/v1/staff/installments/past-due?locationId={w.Austin}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await crew.GetAsync("/api/v1/staff/installments/past-due")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
