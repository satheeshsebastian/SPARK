using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Spark.Api.Tests.Health;
using Spark.Domain.Identity;
using Spark.Infrastructure.Persistence;

namespace Spark.Api.Tests.Identity;

public class AccountApiTests
{
    private const string Password = "Correct-Horse-9";
    private static string Email() => $"api-{Guid.NewGuid():N}@example.com";

    private static SparkApiFactory NewFactory() => new("InMemory", "account-" + Guid.NewGuid());

    private static async Task<(HttpStatusCode, JsonElement)> Post(HttpClient c, string path, object body)
    {
        var res = await c.PostAsJsonAsync(path, body);
        var text = await res.Content.ReadAsStringAsync();
        return (res.StatusCode, text.Length == 0 ? default : JsonDocument.Parse(text).RootElement);
    }

    [Fact]
    public async Task Register_WhenValid_ShouldReturn202StoreHashedAccountAndQueueEmail()
    {
        using var f = NewFactory();
        var email = Email();

        var (status, _) = await Post(f.CreateClient(), "/api/v1/auth/register", new { email, password = Password, name = "Jordan Rivera" });

        status.Should().Be(HttpStatusCode.Accepted);
        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
        db.Set<Account>().Should().ContainSingle(a => a.NormalizedEmail == email && a.PasswordHash != Password);
        db.Set<QueuedEmail>().Should().ContainSingle(m => m.To == email && m.Template == "verify-email");
    }

    [Fact]
    public async Task Register_WhenPasswordWeak_ShouldReturn422PasswordPolicy()
    {
        using var f = NewFactory();

        var (status, body) = await Post(f.CreateClient(), "/api/v1/auth/register", new { email = Email(), password = "short", name = "J" });

        status.Should().Be((HttpStatusCode)422);
        body.GetProperty("code").GetString().Should().Be("PASSWORD_POLICY");
    }

    [Fact]
    public async Task Register_WhenEmailInvalid_ShouldReturn422WithFieldError()
    {
        using var f = NewFactory();

        var (status, body) = await Post(f.CreateClient(), "/api/v1/auth/register", new { email = "jordan@", password = Password, name = "J" });

        status.Should().Be((HttpStatusCode)422);
        body.GetProperty("fields").GetProperty("email").GetString().Should().Contain("valid email");
    }

    [Fact]
    public async Task Register_WhenBodyMissing_ShouldReturn400()
    {
        using var f = NewFactory();
        var res = await f.CreateClient().PostAsync("/api/v1/auth/register", new StringContent("null", System.Text.Encoding.UTF8, "application/json"));
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task SignIn_WhenValid_ShouldReturn200WithTokens()
    {
        using var f = NewFactory();
        var c = f.CreateClient();
        var email = Email();
        await Post(c, "/api/v1/auth/register", new { email, password = Password, name = "J" });

        var (status, body) = await Post(c, "/api/v1/auth/signin", new { email, password = Password });

        status.Should().Be(HttpStatusCode.OK);
        body.GetProperty("accessToken").GetString().Should().NotBeNullOrEmpty();
        body.GetProperty("refreshToken").GetString().Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task SignIn_WhenWrongPasswordOrUnknownEmail_ShouldReturnIdenticalGeneric401()
    {
        using var f = NewFactory();
        var c = f.CreateClient();
        var email = Email();
        await Post(c, "/api/v1/auth/register", new { email, password = Password, name = "J" });

        var (s1, b1) = await Post(c, "/api/v1/auth/signin", new { email, password = "wrong-password-1!" });
        var (s2, b2) = await Post(c, "/api/v1/auth/signin", new { email = Email(), password = "wrong-password-1!" });

        s1.Should().Be(HttpStatusCode.Unauthorized);
        s2.Should().Be(HttpStatusCode.Unauthorized);
        b1.GetRawText().Should().Be(b2.GetRawText());
        b1.GetProperty("message").GetString().Should().Be("Email or password is incorrect.");
    }

    [Fact]
    public async Task SignIn_WhenSixthAttemptAfterFiveFailures_ShouldReturn429ThrottledWithSameMessageForUnknownEmail()
    {
        using var f = NewFactory();
        var c = f.CreateClient();
        var email = Email();
        var unknown = Email();
        await Post(c, "/api/v1/auth/register", new { email, password = Password, name = "J" });
        for (var i = 0; i < 5; i++)
        {
            await Post(c, "/api/v1/auth/signin", new { email, password = "wrong-password-1!" });
            await Post(c, "/api/v1/auth/signin", new { email = unknown, password = "wrong-password-1!" });
        }

        var (s1, b1) = await Post(c, "/api/v1/auth/signin", new { email, password = Password });
        var (s2, b2) = await Post(c, "/api/v1/auth/signin", new { email = unknown, password = Password });

        s1.Should().Be((HttpStatusCode)429);
        s2.Should().Be((HttpStatusCode)429);
        b1.GetProperty("code").GetString().Should().Be("THROTTLED");
        b1.GetRawText().Should().Be(b2.GetRawText());
        b1.GetRawText().Should().NotContain(email);
    }

    [Fact]
    public async Task SignIn_WhenBodyMissing_ShouldReturnGeneric401()
    {
        using var f = NewFactory();
        var res = await f.CreateClient().PostAsync("/api/v1/auth/signin", new StringContent("null", System.Text.Encoding.UTF8, "application/json"));
        res.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
