using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Spark.Api.Tests.Health;
using Spark.Application.Checkout;
using Spark.Domain.AdminCatalog;
using Spark.Domain.Catalog;
using Spark.Domain.Checkout;
using Spark.Domain.Locations;
using Spark.Domain.Packages;
using Spark.Infrastructure.Persistence;

namespace Spark.Api.Tests.Checkout;

public class CheckoutValidationApiTests
{
    private const string Password = "Correct-Horse-9";
    private const string ValidateUrl = "/api/v1/checkout/validate";
    private const string LinesUrl = "/api/v1/me/cart/lines";

    private sealed class StubTax : ITaxService
    {
        public List<TaxRequest> Requests { get; } = [];
        public bool Down { get; set; }
        public long Tax { get; set; } = 8250;
        public Task<TaxResponse> CalculateAsync(TaxRequest request, CancellationToken ct = default)
        {
            Requests.Add(request);
            return Down
                ? Task.FromException<TaxResponse>(new TaxServiceUnavailableException("down"))
                : Task.FromResult(new TaxResponse(Tax, 8.25m, "TX", [new TaxLineResult(request.Lines[0].LineId, Tax)], "ref-api"));
        }
    }

    private sealed record World(Guid PackageId, Guid SpringPackageId, Guid Signature, Guid Living);

    private static SparkApiFactory NewApp() => new("InMemory", "checkout-" + Guid.NewGuid());

    private static WebApplicationFactory<Program> WithTax(SparkApiFactory f, StubTax tax) =>
        f.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<ITaxService>(tax)));

    private static async Task<JsonElement> Json(HttpResponseMessage r) => JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;

    private static async Task<HttpClient> Customer(WebApplicationFactory<Program> f)
    {
        var c = f.CreateClient();
        var email = $"api-{Guid.NewGuid():N}@example.com";
        (await c.PostAsJsonAsync("/api/v1/auth/register", new { email, password = Password, name = "Jordan Rivera" })).StatusCode.Should().Be(HttpStatusCode.Accepted);
        var res = await c.PostAsJsonAsync("/api/v1/auth/signin", new { email, password = Password });
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await Json(res)).GetProperty("refreshToken").GetString());
        return c;
    }

    private static async Task<Guid> AddHome(HttpClient c)
    {
        var res = await c.PostAsJsonAsync("/api/v1/me/homes", new
        {
            nickname = "Maple Lane", street = "412 Maple St", city = "Plano", state = "TX", zip = "75074", country = "US", homeType = "single-family", sizeSqFt = 2400,
        });
        res.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await Json(res)).GetProperty("id").GetGuid();
    }

    private static Package NewPackage(string name, string collection, Season season, Guid tier, Guid living)
    {
        var p = Package.Create(name, collection, 3, 5, season.Id, "Cozy", "https://cdn.example.com/p.jpg", "Porch");
        p.ReplacePart(PackagePartKind.Interior, [new(living, false, null, []), new(Guid.NewGuid(), false, null, []), new(Guid.NewGuid(), false, null, [])]);
        p.ReplacePart(PackagePartKind.Exterior, [new(Guid.NewGuid(), false, null, [])]);
        var past = DateTimeOffset.UtcNow.AddDays(-1);
        p.SetPrices([new(PackagePartKind.Interior, tier, 56000, 13000, past), new(PackagePartKind.Exterior, tier, 43000, null, past)], past);
        p.Publish();
        return p;
    }

    private static World Seed(WebApplicationFactory<Program> app)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var fall = Season.Create("Fall", 2026, today.AddDays(-10), today.AddDays(30), today.AddDays(31), today.AddDays(60));
        var spring = Season.Create("Spring", 2027, today.AddDays(-10), today.AddDays(30), today.AddDays(31), today.AddDays(60));
        var signature = Tier.Create("SIGNATURE", "Signature", null, null);
        var living = Guid.NewGuid();
        var p = NewPackage("Fall Cozy Home", "Fall", fall, signature.Id, living);
        var sp = NewPackage("Spring Blossom", "Spring", spring, signature.Id, living);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
        db.Set<Season>().AddRange(fall, spring);
        db.Set<Tier>().Add(signature);
        db.Set<Package>().AddRange(p, sp);
        db.Set<Location>().Add(Location.Create("Plano", "America/Chicago", ["75074"], 4));
        db.SaveChanges();
        return new World(p.Id, sp.Id, signature.Id, living);
    }

    private static object Line(World w, Guid home, Guid? package = null) => new
    {
        packageId = package ?? w.PackageId, scope = "BOTH", tierId = w.Signature, rooms = 3, roomTypes = new[] { w.Living, w.Living, w.Living },
        areas = Array.Empty<Guid>(), addOns = Array.Empty<object>(), homeId = home,
    };

    private static async Task<(HttpClient Client, World World, StubTax Tax, WebApplicationFactory<Program> App)> Ready(bool twoSeasons = false)
    {
        var tax = new StubTax();
        var app = WithTax(NewApp(), tax);
        var w = Seed(app);
        var c = await Customer(app);
        var home = await AddHome(c);
        (await c.PostAsJsonAsync(LinesUrl, Line(w, home))).StatusCode.Should().Be(HttpStatusCode.Created);
        if (twoSeasons) (await c.PostAsJsonAsync(LinesUrl, Line(w, home, w.SpringPackageId))).StatusCode.Should().Be(HttpStatusCode.Created);
        return (c, w, tax, app);
    }

    private static int StoredValidations(WebApplicationFactory<Program> app)
    {
        using var scope = app.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<SparkDbContext>().Set<CheckoutValidation>().Count();
    }

    [Fact]
    public async Task Validate_WhenSignedOut_ShouldReturn401()
    {
        using var app = NewApp();

        (await app.CreateClient().PostAsJsonAsync(ValidateUrl, new { })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Validate_WhenCartEmpty_ShouldReturn422()
    {
        using var app = WithTax(NewApp(), new StubTax());
        var c = await Customer(app);

        var res = await c.PostAsJsonAsync(ValidateUrl, new { });

        res.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await Json(res)).GetProperty("code").GetString().Should().Be("CART_EMPTY");
    }

    [Fact]
    public async Task Validate_ShouldReturnItemizedSummaryAndSendAddressAndTaxableAmountToTheTaxService()
    {
        var (c, _, tax, app) = await Ready();
        using var keep = app;

        var res = await c.PostAsJsonAsync(ValidateUrl, new { });

        res.StatusCode.Should().Be(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        var j = await Json(res);
        j.GetProperty("subtotal").GetProperty("minor").GetInt64().Should().Be(99000);
        j.GetProperty("lines")[0].GetProperty("items").EnumerateArray().Select(i => i.GetProperty("kind").GetString()).Should().Contain(["INTERIOR", "EXTERIOR"]);
        j.GetProperty("lines")[0].GetProperty("serviceDate").ValueKind.Should().Be(JsonValueKind.String);
        j.GetProperty("tax").GetProperty("amount").GetProperty("minor").GetInt64().Should().Be(8250);
        j.GetProperty("fees").GetProperty("minor").GetInt64().Should().Be(0);
        j.GetProperty("totalDue").GetProperty("minor").GetInt64().Should().Be(99000 + 8250);
        j.GetProperty("totalDue").GetProperty("currency").GetString().Should().Be("USD");
        var sent = tax.Requests.Single();
        sent.Address.Street.Should().Be("412 Maple St");
        sent.Address.Zip.Should().Be("75074");
        sent.Lines.Single().TaxableMinor.Should().Be(99000);
        StoredValidations(app).Should().Be(1);
    }

    [Fact]
    public async Task Validate_WhenTaxServiceDown_ShouldReturn503RetryableAndStoreNothing()
    {
        var (c, _, tax, app) = await Ready();
        using var keep = app;
        tax.Down = true;

        var res = await c.PostAsJsonAsync(ValidateUrl, new { });

        res.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        var j = await Json(res);
        j.GetProperty("code").GetString().Should().Be("TAX_UNAVAILABLE");
        j.GetProperty("retryable").GetBoolean().Should().BeTrue();
        j.GetProperty("message").GetString().Should().Contain("never guess tax");
        StoredValidations(app).Should().Be(0);
    }

    [Fact]
    public async Task Validate_WhenTaxServiceNotConfigured_ShouldAlsoBlock()
    {
        using var app = NewApp(); // real HttpTaxService, no TaxService:BaseUrl
        var w = Seed(app);
        var c = await Customer(app);
        var home = await AddHome(c);
        await c.PostAsJsonAsync(LinesUrl, Line(w, home));

        var res = await c.PostAsJsonAsync(ValidateUrl, new { });

        res.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        StoredValidations(app).Should().Be(0);
    }

    [Fact]
    public async Task Validate_WhenTaxChangesAfterThePreviousValidation_ShouldReturn409PriceChangedWithNewQuote()
    {
        var (c, _, tax, app) = await Ready();
        using var keep = app;
        var first = await Json(await c.PostAsJsonAsync(ValidateUrl, new { }));
        tax.Tax = 9100;

        var res = await c.PostAsJsonAsync(ValidateUrl, new { previousValidationId = first.GetProperty("validationId").GetGuid() });

        res.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var j = await Json(res);
        j.GetProperty("code").GetString().Should().Be("PRICE_CHANGED");
        j.GetProperty("changes").EnumerateArray().Select(x => x.GetProperty("kind").GetString()).Should().Contain("TAX");
        j.GetProperty("quote").GetProperty("tax").GetProperty("amount").GetProperty("minor").GetInt64().Should().Be(9100);
    }

    [Fact]
    public async Task Validate_WhenPlanSpansSeasons_ShouldReturnScheduleThatSumsToTotalAndRecordAcceptance()
    {
        var (c, _, _, app) = await Ready(twoSeasons: true);
        using var keep = app;

        var j = await Json(await c.PostAsJsonAsync(ValidateUrl, new { acceptSchedule = true }));

        var schedule = j.GetProperty("schedule");
        schedule.GetProperty("required").GetBoolean().Should().BeTrue();
        schedule.GetProperty("accepted").GetBoolean().Should().BeTrue();
        schedule.GetProperty("renewalTerms").GetString().Should().NotBeNullOrWhiteSpace();
        schedule.GetProperty("installments").EnumerateArray().Sum(i => i.GetProperty("amount").GetProperty("minor").GetInt64())
            .Should().Be(j.GetProperty("totalDue").GetProperty("minor").GetInt64());
        using var scope = app.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<SparkDbContext>().Set<CheckoutValidation>().Single().ScheduleAccepted.Should().BeTrue();
    }

    [Fact]
    public async Task Validate_WhenPointsNegative_ShouldReturn400()
    {
        var (c, _, _, app) = await Ready();
        using var keep = app;

        var res = await c.PostAsJsonAsync(ValidateUrl, new { pointsToApply = -5 });

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Json(res)).GetProperty("errors").TryGetProperty("pointsToApply", out _).Should().BeTrue();
    }
}
