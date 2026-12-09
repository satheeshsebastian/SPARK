using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Spark.Api.Tests.Health;

namespace Spark.Api.Tests.Customers;

public class PreferenceApiTests
{
    private const string Password = "Correct-Horse-9";
    private const string Path = "/api/v1/me/preferences";

    private static SparkApiFactory NewFactory() => new("InMemory", "prefs-" + Guid.NewGuid());

    private static async Task<HttpClient> SignedIn(SparkApiFactory f)
    {
        var c = f.CreateClient();
        var email = $"pref-{Guid.NewGuid():N}@example.com";
        (await c.PostAsJsonAsync("/api/v1/auth/register", new { email, password = Password, name = "Jordan Rivera" })).StatusCode.Should().Be(HttpStatusCode.Accepted);
        var res = await c.PostAsJsonAsync("/api/v1/auth/signin", new { email, password = Password });
        var body = JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement;
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body.GetProperty("refreshToken").GetString());
        return c;
    }

    private static async Task<JsonElement> Json(HttpResponseMessage r) => JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;

    [Theory]
    [InlineData("GET")]
    [InlineData("PUT")]
    public async Task Preferences_WhenNoOrBadCredential_ShouldReturn401(string method)
    {
        using var f = NewFactory();
        var c = f.CreateClient();
        (await c.SendAsync(new HttpRequestMessage(new HttpMethod(method), Path))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "not-a-session");
        (await c.SendAsync(new HttpRequestMessage(new HttpMethod(method), Path))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Get_WhenNothingSaved_ShouldReturnEmptyLists()
    {
        using var f = NewFactory();
        var c = await SignedIn(f);
        var res = await c.GetAsync(Path);
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var j = await Json(res);
        j.GetProperty("roomTypes").GetArrayLength().Should().Be(0);
        j.GetProperty("styles").GetArrayLength().Should().Be(0);
        j.GetProperty("colors").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Put_WhenValid_ShouldPersistAndBeUpdatableAtAnyTime()
    {
        using var f = NewFactory();
        var c = await SignedIn(f);

        var put = await c.PutAsJsonAsync(Path, new
        {
            roomTypes = new[] { "Entryway", "Porch" }, styles = new[] { "Classic", "Cottage" }, colors = new[] { "Red and gold" },
            specialRequests = "Pet-safe materials please.",
        });
        put.StatusCode.Should().Be(HttpStatusCode.OK);

        var first = await Json(await c.GetAsync(Path));
        first.GetProperty("roomTypes").EnumerateArray().Select(e => e.GetString()).Should().Equal("Entryway", "Porch");
        first.GetProperty("specialRequests").GetString().Should().Be("Pet-safe materials please.");

        (await c.PutAsJsonAsync(Path, new { roomTypes = new[] { "Kitchen" }, styles = Array.Empty<string>(), colors = new[] { "Teal" }, specialRequests = (string?)null }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        var second = await Json(await c.GetAsync(Path));
        second.GetProperty("roomTypes").EnumerateArray().Select(e => e.GetString()).Should().Equal("Kitchen");
        second.GetProperty("styles").GetArrayLength().Should().Be(0);
        second.GetProperty("colors").EnumerateArray().Select(e => e.GetString()).Should().Equal("Teal");
        second.GetProperty("specialRequests").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task Put_WhenInvalid_ShouldReturn422WithFieldErrorsAndNotSave()
    {
        using var f = NewFactory();
        var c = await SignedIn(f);

        var res = await c.PutAsJsonAsync(Path, new { roomTypes = new[] { "Garage" }, styles = new[] { "Classic" }, colors = Array.Empty<string>(), specialRequests = new string('x', 501) });
        res.StatusCode.Should().Be((HttpStatusCode)422);
        var fields = (await Json(res)).GetProperty("fields");
        fields.TryGetProperty("roomTypes", out _).Should().BeTrue();
        fields.TryGetProperty("specialRequests", out _).Should().BeTrue();

        (await Json(await c.GetAsync(Path))).GetProperty("styles").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Put_WhenBodyMissing_ShouldReturn400()
    {
        using var f = NewFactory();
        var c = await SignedIn(f);
        var req = new HttpRequestMessage(HttpMethod.Put, Path) { Content = new StringContent("null", System.Text.Encoding.UTF8, "application/json") };
        (await c.SendAsync(req)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Preferences_ShouldBeIsolatedBetweenCustomers()
    {
        using var f = NewFactory();
        var a = await SignedIn(f);
        var b = await SignedIn(f);
        (await a.PutAsJsonAsync(Path, new { roomTypes = new[] { "Yard" }, styles = Array.Empty<string>(), colors = Array.Empty<string>(), specialRequests = "mine" }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        var theirs = await Json(await b.GetAsync(Path));
        theirs.GetProperty("roomTypes").GetArrayLength().Should().Be(0);
        theirs.GetProperty("specialRequests").ValueKind.Should().Be(JsonValueKind.Null);
    }
}
