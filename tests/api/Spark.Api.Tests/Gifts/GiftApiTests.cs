using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Spark.Api.Tests.Health;
using Spark.Domain.AdminCatalog;
using Spark.Domain.Catalog;
using Spark.Domain.Gifts;
using Spark.Domain.Locations;
using Spark.Domain.Packages;
using Spark.Infrastructure.Persistence;

namespace Spark.Api.Tests.Gifts;

public class GiftApiTests
{
    private const string Password = "Correct-Horse-9";
    private const string GiftsUrl = "/api/v1/gifts";
    private const string TermsUrl = "/api/v1/me/gifts/terms";

    private sealed record World(Guid PackageId, Guid Signature, Guid Living);

    private static SparkApiFactory NewApp() => new("InMemory", "gift-" + Guid.NewGuid());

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

    private static World Seed(SparkApiFactory app)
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

    private static object Body(World w, string? email = "sam@example.com", string? sendDate = null, bool terms = true, string message = "Enjoy the season!") => new
    {
        packageId = w.PackageId, scope = "BOTH", tierId = w.Signature, rooms = 3, roomTypes = new[] { w.Living, w.Living, w.Living },
        areas = Array.Empty<Guid>(), addOns = Array.Empty<object>(), recipientEmail = email, recipientName = "Sam Park", message,
        sendDate = sendDate ?? DateOnly.FromDateTime(DateTime.UtcNow).AddDays(14).ToString("yyyy-MM-dd"), termsAccepted = terms,
    };

    [Fact]
    public async Task Gifts_WhenSignedOut_ShouldReturn401()
    {
        using var app = NewApp();
        var c = app.CreateClient();

        (await c.GetAsync(TermsUrl)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await c.PostAsJsonAsync(GiftsUrl, new { })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // AC-063
    [Fact]
    public async Task Terms_ShouldReturnNonRefundableTermAndServiceAreaRestrictions()
    {
        using var app = NewApp();
        Seed(app);
        var c = await Customer(app);

        var res = await c.GetAsync(TermsUrl);

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var j = await Json(res);
        j.GetProperty("nonRefundable").GetString().Should().Contain("non-refundable once sent");
        j.GetProperty("restrictions").GetArrayLength().Should().BeGreaterThan(0);
        j.GetProperty("serviceAreas")[0].GetProperty("name").GetString().Should().Be("Plano");
        j.GetProperty("serviceAreas")[0].GetProperty("postalCodes")[0].GetString().Should().Be("75074");
    }

    // AC-062
    [Fact]
    public async Task Post_WhenValid_ShouldStoreGiftWithPackageSelectionAndAddItToTheCart()
    {
        using var app = NewApp();
        var w = Seed(app);
        var c = await Customer(app);

        var res = await c.PostAsJsonAsync(GiftsUrl, Body(w));

        res.StatusCode.Should().Be(HttpStatusCode.Created, await res.Content.ReadAsStringAsync());
        var j = await Json(res);
        j.GetProperty("packageName").GetString().Should().Be("Fall Cozy Home");
        j.GetProperty("scope").GetString().Should().Be("BOTH");
        j.GetProperty("rooms").GetInt32().Should().Be(3);
        j.GetProperty("recipientEmail").GetString().Should().Be("sam@example.com");
        j.GetProperty("price").GetProperty("minor").GetInt64().Should().Be(99000);
        j.GetProperty("termsAccepted").GetBoolean().Should().BeTrue();
        j.GetProperty("status").GetString().Should().Be("PENDING_PAYMENT");

        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
            var g = db.Set<Gift>().Single();
            g.PackageId.Should().Be(w.PackageId);
            g.TierId.Should().Be(w.Signature);
            g.Message.Should().Be("Enjoy the season!");
            g.SendDate.Should().Be(DateOnly.FromDateTime(DateTime.UtcNow).AddDays(14));
        }

        var cart = await Json(await c.GetAsync("/api/v1/me/cart?groupBy=recipient"));
        cart.GetProperty("groups")[0].GetProperty("label").GetString().Should().Be("Gift for: Sam Park");
    }

    // AC-063
    [Fact]
    public async Task Post_WhenTermsNotAccepted_ShouldReturn400AndStoreNothing()
    {
        using var app = NewApp();
        var w = Seed(app);
        var c = await Customer(app);

        var res = await c.PostAsJsonAsync(GiftsUrl, Body(w, terms: false));

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Json(res)).GetProperty("errors").TryGetProperty("termsAccepted", out _).Should().BeTrue();
        using var scope = app.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<SparkDbContext>().Set<Gift>().Should().BeEmpty();
        (await Json(await c.GetAsync("/api/v1/me/cart"))).GetProperty("lineCount").GetInt32().Should().Be(0);
    }

    [Fact]
    public async Task Post_WhenEmailOrSendDateInvalid_ShouldReturn400WithFieldErrors()
    {
        using var app = NewApp();
        var w = Seed(app);
        var c = await Customer(app);

        var res = await c.PostAsJsonAsync(GiftsUrl, Body(w, email: "nope", sendDate: "2020-01-01"));

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var errors = (await Json(res)).GetProperty("errors");
        errors.TryGetProperty("recipientEmail", out _).Should().BeTrue();
        errors.TryGetProperty("sendDate", out _).Should().BeTrue();
    }

    [Fact]
    public async Task Post_WhenPackageUnknown_ShouldBeRejected()
    {
        using var app = NewApp();
        var w = Seed(app);
        var c = await Customer(app);
        var body = new { packageId = Guid.NewGuid(), scope = "BOTH", tierId = w.Signature, rooms = 3, recipientEmail = "sam@example.com", sendDate = DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd"), termsAccepted = true };

        var res = await c.PostAsJsonAsync(GiftsUrl, body);

        res.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }
}
