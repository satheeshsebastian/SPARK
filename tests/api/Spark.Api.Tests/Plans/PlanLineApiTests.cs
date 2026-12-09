using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Spark.Api.Tests.Health;
using Spark.Domain.AdminCatalog;
using Spark.Domain.Packages;
using Spark.Infrastructure.Persistence;

namespace Spark.Api.Tests.Plans;

public class PlanLineApiTests
{
    private const string Password = "Correct-Horse-9";

    private static SparkApiFactory NewApp() => new("InMemory", "planlines-" + Guid.NewGuid());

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

    private static async Task<Guid> AddHome(HttpClient c)
    {
        var res = await c.PostAsJsonAsync("/api/v1/me/homes", new
        {
            nickname = "Home", street = "412 Maple St", city = "Plano", state = "TX", zip = "75074", country = "US", homeType = "single-family", sizeSqFt = 2400,
        });
        res.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await Json(res)).GetProperty("id").GetGuid();
    }

    /// <summary>Seeds a season whose booking window starts/ends relative to today (UTC).</summary>
    private static Season SeedSeason(SparkApiFactory app, string collection, int year, int opensInDays, int closesInDays)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var s = Season.Create(collection, year, today.AddDays(opensInDays), today.AddDays(closesInDays), today.AddDays(closesInDays + 1), today.AddDays(closesInDays + 30));
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
        db.Set<Season>().Add(s);
        db.SaveChanges();
        return s;
    }

    private static Guid SeedPackage(SparkApiFactory app, string name, string collection, Season? window, bool publish = true)
    {
        var p = Package.Create(name, collection, 3, 8, window?.Id, "Cozy", "https://cdn.example.com/p.jpg", "Porch");
        if (publish) p.Publish();
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
        db.Set<Package>().Add(p);
        db.SaveChanges();
        return p.Id;
    }

    private static string Lines(Guid plan) => $"/api/v1/me/plans/{plan}/lines";

    // ---- AC-032 ----
    [Fact]
    public async Task Seasons_ShouldListOpenSelectableAndClosedWithOpeningDate()
    {
        using var app = NewApp();
        SeedSeason(app, "Fall", 2026, -10, 30);
        var xmas = SeedSeason(app, "Christmas", 2026, 20, 50);

        var j = await Json(await app.CreateClient().GetAsync("/api/v1/seasons"));

        var seasons = j.GetProperty("seasons").EnumerateArray().ToList();
        seasons.Single(s => s.GetProperty("collection").GetString() == "Fall").GetProperty("selectable").GetBoolean().Should().BeTrue();
        var c = seasons.Single(s => s.GetProperty("collection").GetString() == "Christmas");
        c.GetProperty("selectable").GetBoolean().Should().BeFalse();
        c.GetProperty("bookingOpens").GetString().Should().Be(xmas.BookingOpens.ToString("yyyy-MM-dd"));
    }

    [Fact]
    public async Task Add_WhenSeasonIsClosed_ShouldReturn422WithOpeningDate()
    {
        using var app = NewApp();
        var c = await Customer(app);
        var home = await AddHome(c);
        var xmas = SeedSeason(app, "Christmas", 2026, 20, 50);
        var pkg = SeedPackage(app, "Christmas Classic", "Christmas", xmas);

        var res = await c.PostAsJsonAsync(Lines(Guid.NewGuid()), new { homeId = home, selections = new[] { new { season = "Christmas", year = 2026, packageId = pkg } } });

        res.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        var j = await Json(res);
        j.GetProperty("code").GetString().Should().Be("SEASON_NOT_OPEN");
        j.GetProperty("message").GetString().Should().Contain(xmas.BookingOpens.ToString("yyyy-MM-dd"));
    }

    // ---- AC-033 ----
    [Fact]
    public async Task Add_WhenSeveralSeasonsAndYears_ShouldCreateOneLineEachAndListThem()
    {
        using var app = NewApp();
        var c = await Customer(app);
        var home = await AddHome(c);
        var plan = Guid.NewGuid();
        var fall = SeedSeason(app, "Fall", 2026, -10, 30);
        var spring = SeedSeason(app, "Spring", 2027, -5, 200);
        var fallPkg = SeedPackage(app, "Fall Cozy", "Fall", fall);
        var springPkg = SeedPackage(app, "Spring Blossom", "Spring", spring);

        var res = await c.PostAsJsonAsync(Lines(plan), new
        {
            homeId = home,
            selections = new[] { new { season = "Fall", year = 2026, packageId = fallPkg }, new { season = "Spring", year = 2027, packageId = springPkg } },
        });

        res.StatusCode.Should().Be(HttpStatusCode.Created);
        (await Json(res)).GetProperty("lines").GetArrayLength().Should().Be(2);
        var list = (await Json(await c.GetAsync(Lines(plan)))).GetProperty("lines").EnumerateArray().ToList();
        list.Select(l => l.GetProperty("packageName").GetString()).Should().BeEquivalentTo("Fall Cozy", "Spring Blossom");
        list.Select(l => l.GetProperty("year").GetInt32()).Should().BeEquivalentTo([2026, 2027]);
        list.Should().OnlyContain(l => l.GetProperty("homeId").GetGuid() == home);
    }

    [Fact]
    public async Task Add_WhenSeasonAndYearAlreadyInPlan_ShouldReturn409()
    {
        using var app = NewApp();
        var c = await Customer(app);
        var home = await AddHome(c);
        var plan = Guid.NewGuid();
        var fall = SeedSeason(app, "Fall", 2026, -10, 30);
        var pkg = SeedPackage(app, "Fall Cozy", "Fall", fall);
        var body = new { homeId = home, selections = new[] { new { season = "Fall", year = 2026, packageId = pkg } } };
        (await c.PostAsJsonAsync(Lines(plan), body)).StatusCode.Should().Be(HttpStatusCode.Created);

        var res = await c.PostAsJsonAsync(Lines(plan), body);

        res.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await Json(res)).GetProperty("code").GetString().Should().Be("DUPLICATE_LINE");
    }

    [Fact]
    public async Task Add_WhenBodyInvalid_ShouldReturn400WithFieldErrors()
    {
        using var app = NewApp();
        var c = await Customer(app);

        var res = await c.PostAsJsonAsync(Lines(Guid.NewGuid()), new { selections = new[] { new { season = "Autumn", year = 1999 } } });

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var errors = (await Json(res)).GetProperty("errors");
        errors.TryGetProperty("homeId", out _).Should().BeTrue();
        errors.TryGetProperty("selections[0].season", out _).Should().BeTrue();
        (await c.PostAsJsonAsync(Lines(Guid.NewGuid()), new { })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    // ---- AC-034 ----
    [Fact]
    public async Task Add_WhenPackageIsDraftWrongCollectionOrOutsideWindow_ShouldReturn422WithReason()
    {
        using var app = NewApp();
        var c = await Customer(app);
        var home = await AddHome(c);
        var fall = SeedSeason(app, "Fall", 2026, -10, 30);
        var oldFall = SeedSeason(app, "Fall", 2025, -400, -300);
        var spring = SeedSeason(app, "Spring", 2027, -5, 200);
        var draft = SeedPackage(app, "Draft", "Fall", fall, publish: false);
        var springPkg = SeedPackage(app, "Spring Blossom", "Spring", spring);
        var stale = SeedPackage(app, "Fall Old", "Fall", oldFall);

        async Task<JsonElement> Try(Guid pkg, int expectedStatus = 422)
        {
            var res = await c.PostAsJsonAsync(Lines(Guid.NewGuid()), new { homeId = home, selections = new[] { new { season = "Fall", year = 2026, packageId = pkg } } });
            ((int)res.StatusCode).Should().Be(expectedStatus);
            return await Json(res);
        }

        (await Try(draft)).GetProperty("code").GetString().Should().Be("PACKAGE_NOT_AVAILABLE");
        (await Try(Guid.NewGuid())).GetProperty("code").GetString().Should().Be("PACKAGE_NOT_AVAILABLE");
        (await Try(springPkg)).GetProperty("code").GetString().Should().Be("PACKAGE_WRONG_COLLECTION");
        var window = await Try(stale);
        window.GetProperty("code").GetString().Should().Be("PACKAGE_OUT_OF_WINDOW");
        window.GetProperty("reason").GetString().Should().Contain("Fall Old").And.Contain("can only be booked from");
    }

    [Fact]
    public async Task ChangePackage_ShouldReplaceThenRejectInvalidAndDelete()
    {
        using var app = NewApp();
        var c = await Customer(app);
        var home = await AddHome(c);
        var plan = Guid.NewGuid();
        var fall = SeedSeason(app, "Fall", 2026, -10, 30);
        var a = SeedPackage(app, "Fall Cozy", "Fall", fall);
        var b = SeedPackage(app, "Fall Grand", "Fall", fall);
        var spring = SeedSeason(app, "Spring", 2027, -5, 200);
        var springPkg = SeedPackage(app, "Spring Blossom", "Spring", spring);
        var created = await Json(await c.PostAsJsonAsync(Lines(plan), new { homeId = home, selections = new[] { new { season = "Fall", year = 2026, packageId = a } } }));
        var lineId = created.GetProperty("lines")[0].GetProperty("id").GetGuid();

        var put = await c.PutAsJsonAsync($"{Lines(plan)}/{lineId}", new { packageId = b });
        put.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Json(put)).GetProperty("packageName").GetString().Should().Be("Fall Grand");
        (await c.PutAsJsonAsync($"{Lines(plan)}/{lineId}", new { packageId = springPkg })).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await c.PutAsJsonAsync($"{Lines(plan)}/{lineId}", new { })).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        (await c.DeleteAsync($"{Lines(plan)}/{lineId}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await c.DeleteAsync($"{Lines(plan)}/{lineId}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Json(await c.GetAsync(Lines(plan)))).GetProperty("lines").GetArrayLength().Should().Be(0);
    }

    // ---- authorization ----
    [Fact]
    public async Task AllVerbs_WhenNoOrBadCredential_ShouldReturn401()
    {
        using var app = NewApp();
        var path = Lines(Guid.NewGuid());
        foreach (var token in new string?[] { null, "not-a-session" })
        {
            var c = app.CreateClient();
            if (token is not null) c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            (await c.GetAsync(path)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await c.PostAsJsonAsync(path, new { })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await c.PutAsJsonAsync($"{path}/{Guid.NewGuid()}", new { })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await c.DeleteAsync($"{path}/{Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }
    }

    [Fact]
    public async Task Lines_WhenHomeOrLineBelongsToAnotherCustomer_ShouldReturn404AndHideLines()
    {
        using var app = NewApp();
        var owner = await Customer(app);
        var home = await AddHome(owner);
        var plan = Guid.NewGuid();
        var fall = SeedSeason(app, "Fall", 2026, -10, 30);
        var pkg = SeedPackage(app, "Fall Cozy", "Fall", fall);
        var body = new { homeId = home, selections = new[] { new { season = "Fall", year = 2026, packageId = pkg } } };
        var lineId = (await Json(await owner.PostAsJsonAsync(Lines(plan), body))).GetProperty("lines")[0].GetProperty("id").GetGuid();
        var other = await Customer(app);

        (await other.PostAsJsonAsync(Lines(plan), body)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Json(await other.GetAsync(Lines(plan)))).GetProperty("lines").GetArrayLength().Should().Be(0);
        (await other.PutAsJsonAsync($"{Lines(plan)}/{lineId}", new { packageId = pkg })).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await other.DeleteAsync($"{Lines(plan)}/{lineId}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Json(await owner.GetAsync(Lines(plan)))).GetProperty("lines").GetArrayLength().Should().Be(1);
    }
}
