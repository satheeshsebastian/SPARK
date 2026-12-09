using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Spark.Api.Tests.Health;
using Spark.Application.Privacy;

namespace Spark.Api.Tests.Privacy;

public class DataSubjectApiTests
{
    private const string Password = "Correct-Horse-9";

    private sealed class CaptureLogger(List<string> sink) : ILoggerProvider, ILogger
    {
        public ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (sink) sink.Add(formatter(state, exception) + exception);
        }
        public void Dispose() { }
    }

    private static SparkApiFactory NewFactory() => new("InMemory", "privacy-" + Guid.NewGuid());

    private static async Task<(HttpClient Client, string Email)> SignedIn(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> f, string name = "Jordan Rivera")
    {
        var c = f.CreateClient();
        var email = $"priv-{Guid.NewGuid():N}@example.com";
        (await c.PostAsJsonAsync("/api/v1/auth/register", new { email, password = Password, name })).StatusCode.Should().Be(HttpStatusCode.Accepted);
        var res = await c.PostAsJsonAsync("/api/v1/auth/signin", new { email, password = Password });
        var body = JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement;
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body.GetProperty("refreshToken").GetString());
        return (c, email);
    }

    private static async Task<JsonElement> Json(HttpResponseMessage r) => JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;

    private static async Task Seed(HttpClient c, string street)
    {
        (await c.PutAsJsonAsync("/api/v1/me/profile", new { name = "Jordan Rivera", email = "jordan.contact@example.com", phone = "(972) 555-0142" })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.PostAsJsonAsync("/api/v1/me/homes", new { nickname = "Main", street, city = "Plano", state = "TX", zip = "75024", country = "US", homeType = "single-family", sizeSqFt = 2400, notes = "Gate code 4411" })).StatusCode.Should().Be(HttpStatusCode.Created);
        (await c.PutAsJsonAsync("/api/v1/me/preferences", new { roomTypes = new[] { "Entryway" }, styles = new[] { "Classic" }, colors = new[] { "Teal" }, specialRequests = "Pet-safe" })).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("POST", "/api/v1/me/privacy/export")]
    [InlineData("GET", "/api/v1/me/privacy/export/3f2504e0-4f89-11d3-9a0c-0305e82c3301")]
    [InlineData("POST", "/api/v1/me/privacy/delete")]
    public async Task Privacy_WhenNoOrBadCredential_ShouldReturn401(string method, string url)
    {
        using var f = NewFactory();
        var c = f.CreateClient();
        (await c.SendAsync(new HttpRequestMessage(new HttpMethod(method), url))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "nope");
        (await c.SendAsync(new HttpRequestMessage(new HttpMethod(method), url))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Export_ShouldReturnOnlyCallersAccountProfileHomesAndPreferences()
    {
        using var f = NewFactory();
        var (me, myEmail) = await SignedIn(f);
        var (other, otherEmail) = await SignedIn(f, "Casey Other");
        await Seed(me, "100 Mine St");
        await Seed(other, "999 Secret Ave");

        var post = await me.PostAsync("/api/v1/me/privacy/export", null);
        post.StatusCode.Should().Be(HttpStatusCode.Accepted);
        post.Headers.CacheControl!.NoStore.Should().BeTrue();
        var job = await Json(post);
        var get = await me.GetAsync($"/api/v1/me/privacy/export/{job.GetProperty("id").GetString()}");
        get.StatusCode.Should().Be(HttpStatusCode.OK);
        var text = await get.Content.ReadAsStringAsync();
        var s = JsonDocument.Parse(text).RootElement.GetProperty("sections");

        s.GetProperty("account").GetProperty("email").GetString().Should().Be(myEmail);
        s.GetProperty("profile").GetProperty("phone").GetString().Should().Be("(972) 555-0142");
        s.GetProperty("homes").EnumerateArray().Should().ContainSingle().Which.GetProperty("street").GetString().Should().Be("100 Mine St");
        s.GetProperty("preferences").GetProperty("colors")[0].GetString().Should().Be("Teal");
        text.Should().NotContain("999 Secret Ave").And.NotContain(otherEmail);
        text.ToLowerInvariant().Should().NotContain("passwordhash").And.NotContain("refreshtoken");
    }

    [Fact]
    public async Task Export_WhenJobBelongsToAnotherCustomer_ShouldReturn404()
    {
        using var f = NewFactory();
        var (me, _) = await SignedIn(f);
        var (other, _) = await SignedIn(f, "Casey Other");
        var job = await Json(await other.PostAsync("/api/v1/me/privacy/export", null));
        var id = job.GetProperty("id").GetString();

        (await me.GetAsync($"/api/v1/me/privacy/export/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await me.GetAsync($"/api/v1/me/privacy/export/{Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await other.GetAsync($"/api/v1/me/privacy/export/{id}")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("{\"confirm\":false}")]
    public async Task Delete_WhenNotConfirmed_ShouldReturn400AndKeepAccount(string? json)
    {
        using var f = NewFactory();
        var (c, _) = await SignedIn(f);
        var res = await c.PostAsync("/api/v1/me/privacy/delete", json is null ? null : new StringContent(json, System.Text.Encoding.UTF8, "application/json"));
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await c.GetAsync("/api/v1/me/profile")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Delete_WhenConfirmed_ShouldEraseCallersDataEndSessionAndLeaveOthersIntact()
    {
        using var f = NewFactory();
        var (me, myEmail) = await SignedIn(f);
        var (other, _) = await SignedIn(f, "Casey Other");
        await Seed(me, "100 Mine St");
        await Seed(other, "999 Secret Ave");

        var res = await me.PostAsJsonAsync("/api/v1/me/privacy/delete", new { confirm = true });
        res.StatusCode.Should().Be(HttpStatusCode.Accepted);
        (await Json(res)).GetProperty("status").GetString().Should().Be("completed");

        (await me.GetAsync("/api/v1/me/profile")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await f.CreateClient().PostAsJsonAsync("/api/v1/auth/signin", new { email = myEmail, password = Password })).IsSuccessStatusCode.Should().BeFalse();
        var homes = await Json(await other.GetAsync("/api/v1/me/homes"));
        homes.GetProperty("homes").EnumerateArray().Should().ContainSingle().Which.GetProperty("street").GetString().Should().Be("999 Secret Ave");
        (await Json(await other.GetAsync("/api/v1/me/preferences"))).GetProperty("colors").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public void Providers_ShouldIncludeCoreSectionsAndAcceptNewOnesThroughDi()
    {
        using var f = NewFactory();
        using var scope = f.Services.CreateScope();
        scope.ServiceProvider.GetServices<IDataSubjectProvider>().Select(p => p.Section)
            .Should().Contain(["account", "profile", "homes", "preferences"]);
    }

    [Fact]
    public async Task Flow_ShouldNeverWritePersonalDataToLogs()
    {
        var logs = new List<string>();
        using var f = NewFactory();
        using var logged = f.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddLogging(l => { l.ClearProviders(); l.SetMinimumLevel(LogLevel.Trace); l.AddProvider(new CaptureLogger(logs)); })));
        var (c, email) = await SignedIn(logged);
        await Seed(c, "100 Mine St");
        var job = await Json(await c.PostAsync("/api/v1/me/privacy/export", null));
        (await c.GetAsync($"/api/v1/me/privacy/export/{job.GetProperty("id").GetString()}")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.PostAsJsonAsync("/api/v1/me/privacy/delete", new { confirm = true })).StatusCode.Should().Be(HttpStatusCode.Accepted);

        logs.Should().NotBeEmpty("the capture provider must actually receive framework logs for this check to mean anything");
        string.Join("\n", logs).Should().NotContain(email).And.NotContain("100 Mine St").And.NotContain("555-0142")
            .And.NotContain("Gate code").And.NotContain("Jordan").And.NotContain(Password);
    }
}
