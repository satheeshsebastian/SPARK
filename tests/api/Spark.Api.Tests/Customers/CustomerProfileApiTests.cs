using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Spark.Api.Tests.Health;
using Spark.Domain.Customers;
using Spark.Infrastructure.Persistence;

namespace Spark.Api.Tests.Customers;

public class CustomerProfileApiTests
{
    private const string Password = "Correct-Horse-9";

    private static SparkApiFactory NewFactory() => new("InMemory", "profile-" + Guid.NewGuid());

    private static async Task<HttpClient> SignedIn(SparkApiFactory f, string name = "Jordan Rivera")
    {
        var c = f.CreateClient();
        var email = $"api-{Guid.NewGuid():N}@example.com";
        (await c.PostAsJsonAsync("/api/v1/auth/register", new { email, password = Password, name })).StatusCode.Should().Be(HttpStatusCode.Accepted);
        var res = await c.PostAsJsonAsync("/api/v1/auth/signin", new { email, password = Password });
        var body = JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement;
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body.GetProperty("refreshToken").GetString());
        return c;
    }

    private static object Home(string street = "412 Maple St", string state = "TX", string zip = "75074", string country = "US") => new
    {
        nickname = "Maple Street house", street, city = "Plano", state, zip, country, homeType = "single-family", sizeSqFt = 2400,
    };

    private static async Task<JsonElement> Json(HttpResponseMessage r) => JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;

    // ---- authorization ----
    [Theory]
    [InlineData("GET", "/api/v1/me/profile")]
    [InlineData("PUT", "/api/v1/me/profile")]
    [InlineData("GET", "/api/v1/me/homes")]
    [InlineData("POST", "/api/v1/me/homes")]
    [InlineData("PUT", "/api/v1/me/homes/3f2504e0-4f89-11d3-9a0c-0305e82c3301")]
    [InlineData("DELETE", "/api/v1/me/homes/3f2504e0-4f89-11d3-9a0c-0305e82c3301")]
    public async Task MeRoutes_WhenNoOrBadCredential_ShouldReturn401(string method, string path)
    {
        using var f = NewFactory();
        var c = f.CreateClient();
        (await c.SendAsync(new HttpRequestMessage(new HttpMethod(method), path))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "not-a-session");
        (await c.SendAsync(new HttpRequestMessage(new HttpMethod(method), path))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // ---- AC-007 ----
    [Fact]
    public async Task Profile_WhenSaved_ShouldPersistAcrossReload()
    {
        using var f = NewFactory();
        var c = await SignedIn(f);

        var first = await Json(await c.GetAsync("/api/v1/me/profile"));
        first.GetProperty("name").GetString().Should().Be("Jordan Rivera");

        var put = await c.PutAsJsonAsync("/api/v1/me/profile", new { name = "Jordan R.", email = "jr@example.com", phone = "(972) 555-0142" });
        put.StatusCode.Should().Be(HttpStatusCode.OK);

        var again = await Json(await c.GetAsync("/api/v1/me/profile"));
        again.GetProperty("name").GetString().Should().Be("Jordan R.");
        again.GetProperty("email").GetString().Should().Be("jr@example.com");
        again.GetProperty("phone").GetString().Should().Be("(972) 555-0142");
    }

    [Fact]
    public async Task Profile_WhenInvalid_ShouldReturn422WithFieldErrors()
    {
        using var f = NewFactory();
        var c = await SignedIn(f);

        var res = await c.PutAsJsonAsync("/api/v1/me/profile", new { name = "", email = "nope", phone = "1" });

        res.StatusCode.Should().Be((HttpStatusCode)422);
        var fields = (await Json(res)).GetProperty("fields");
        fields.TryGetProperty("name", out _).Should().BeTrue();
        fields.TryGetProperty("email", out _).Should().BeTrue();
        fields.TryGetProperty("phone", out _).Should().BeTrue();
    }

    [Fact]
    public async Task Profile_WhenBodyMissing_ShouldReturn400()
    {
        using var f = NewFactory();
        var c = await SignedIn(f);
        var res = await c.PutAsync("/api/v1/me/profile", new StringContent("null", System.Text.Encoding.UTF8, "application/json"));
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Profile_ShouldBeIsolatedPerCustomer()
    {
        using var f = NewFactory();
        var a = await SignedIn(f, "Alice A");
        var b = await SignedIn(f, "Bob B");
        await a.PutAsJsonAsync("/api/v1/me/profile", new { name = "Alice Z", email = "a@example.com", phone = "" });

        (await Json(await b.GetAsync("/api/v1/me/profile"))).GetProperty("name").GetString().Should().Be("Bob B");
    }

    // ---- AC-008 ----
    [Fact]
    public async Task Homes_WhenAdded_ShouldListEditAndRemove()
    {
        using var f = NewFactory();
        var c = await SignedIn(f);

        var add = await c.PostAsJsonAsync("/api/v1/me/homes", Home());
        add.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await Json(add);
        var id = created.GetProperty("id").GetString();
        created.GetProperty("serviceable").ValueKind.Should().Be(JsonValueKind.False);
        created.TryGetProperty("locationId", out _).Should().BeTrue();

        var list = await Json(await c.GetAsync("/api/v1/me/homes"));
        list.GetProperty("homes").EnumerateArray().Should().ContainSingle(h => h.GetProperty("id").GetString() == id);

        var edit = await c.PutAsJsonAsync($"/api/v1/me/homes/{id}", Home(street: "1 New Rd"));
        edit.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Json(await c.GetAsync($"/api/v1/me/homes/{id}"))).GetProperty("street").GetString().Should().Be("1 New Rd");

        (await c.DeleteAsync($"/api/v1/me/homes/{id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await Json(await c.GetAsync("/api/v1/me/homes"))).GetProperty("homes").GetArrayLength().Should().Be(0);
        (await c.GetAsync($"/api/v1/me/homes/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("ON", "75074", "US", "state")]
    [InlineData("TX", "M5V 2T6", "US", "zip")]
    [InlineData("TX", "75074", "CA", "country")]
    public async Task Homes_WhenNonUs_ShouldReturn422WithFieldErrorAndNotSave(string state, string zip, string country, string field)
    {
        using var f = NewFactory();
        var c = await SignedIn(f);

        var res = await c.PostAsJsonAsync("/api/v1/me/homes", Home(state: state, zip: zip, country: country));

        res.StatusCode.Should().Be((HttpStatusCode)422);
        (await Json(res)).GetProperty("fields").TryGetProperty(field, out _).Should().BeTrue();
        (await Json(await c.GetAsync("/api/v1/me/homes"))).GetProperty("homes").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Homes_WhenUpdatingInvalid_ShouldReturn422()
    {
        using var f = NewFactory();
        var c = await SignedIn(f);
        var id = (await Json(await c.PostAsJsonAsync("/api/v1/me/homes", Home()))).GetProperty("id").GetString();
        (await c.PutAsJsonAsync($"/api/v1/me/homes/{id}", Home(state: "ON"))).StatusCode.Should().Be((HttpStatusCode)422);
    }

    [Fact]
    public async Task Homes_WhenBodyMissing_ShouldReturn400()
    {
        using var f = NewFactory();
        var c = await SignedIn(f);
        var res = await c.PostAsync("/api/v1/me/homes", new StringContent("null", System.Text.Encoding.UTF8, "application/json"));
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Homes_WhenOtherCustomersHome_ShouldReturn404ForGetPutDeleteAndStayUnchanged()
    {
        using var f = NewFactory();
        var owner = await SignedIn(f);
        var intruder = await SignedIn(f);
        var id = (await Json(await owner.PostAsJsonAsync("/api/v1/me/homes", Home()))).GetProperty("id").GetString();

        (await intruder.GetAsync($"/api/v1/me/homes/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await intruder.PutAsJsonAsync($"/api/v1/me/homes/{id}", Home(street: "hijack"))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await intruder.DeleteAsync($"/api/v1/me/homes/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Json(await intruder.GetAsync("/api/v1/me/homes"))).GetProperty("homes").GetArrayLength().Should().Be(0);
        (await Json(await owner.GetAsync($"/api/v1/me/homes/{id}"))).GetProperty("street").GetString().Should().Be("412 Maple St");
    }

    [Fact]
    public async Task Homes_ShouldPersistInDatabaseWithUsCountry()
    {
        using var f = NewFactory();
        var c = await SignedIn(f);
        await c.PostAsJsonAsync("/api/v1/me/homes", Home());

        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
        db.Set<CustomerHome>().Should().ContainSingle(h => h.Country == "US" && h.State == "TX" && h.HomeType == HomeType.SingleFamily);
    }

    // ---- AC-009 ----
    [Fact]
    public async Task Homes_WhenSeveralAndOneSelected_ShouldReturnOnlyThatHome()
    {
        using var f = NewFactory();
        var c = await SignedIn(f);
        await c.PostAsJsonAsync("/api/v1/me/homes", Home(street: "1 A St"));
        var b = (await Json(await c.PostAsJsonAsync("/api/v1/me/homes", Home(street: "2 B St")))).GetProperty("id").GetString();

        var selected = await Json(await c.GetAsync($"/api/v1/me/homes/{b}"));

        selected.GetProperty("id").GetString().Should().Be(b);
        selected.GetProperty("street").GetString().Should().Be("2 B St");
        (await Json(await c.GetAsync("/api/v1/me/homes"))).GetProperty("homes").GetArrayLength().Should().Be(2);
    }
}
