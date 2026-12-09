using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Spark.Application;
using Spark.Application.Payments;

namespace Spark.Infrastructure.Payments;

/// <summary>
/// Stand-in for the hosted payment provider until a real one (Stripe Checkout, PayPal or Adyen) is contracted. It never handles card data: the
/// "hosted page" is the app's own simulated provider page, and webhooks are authenticated with an HMAC-SHA256 over the raw body using
/// <c>Payments:WebhookSecret</c> from configuration (no secret is stored in code; without one every webhook is rejected).
/// A real provider replaces this class by implementing <see cref="IPaymentProvider"/>.
/// </summary>
public sealed class SimulatedPaymentProvider(IConfiguration config) : IPaymentProvider, IApplicationService
{
    /// <summary>Name of the request header that carries the signature.</summary>
    public const string SignatureHeader = "X-Spark-Signature";

    public Task<HostedSession> CreateHostedSessionAsync(HostedSessionRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var providerId = "cs_sim_" + request.SessionId.ToString("N");
        return Task.FromResult(new HostedSession(providerId, $"/pay/hosted?session={request.SessionId}"));
    }

    public ProviderEvent? VerifyWebhook(string rawBody, string? signature)
    {
        var secret = config["Payments:WebhookSecret"];
        if (string.IsNullOrEmpty(secret) || string.IsNullOrEmpty(signature) || string.IsNullOrEmpty(rawBody)) return null;
        var expected = Sign(secret, rawBody);
        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(signature.Trim().ToLowerInvariant()))) return null;
        try
        {
            using var doc = JsonDocument.Parse(rawBody);
            var r = doc.RootElement;
            string? Str(string name) => r.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            var id = Str("id");
            var type = Str("type");
            var session = Str("session");
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(type) || string.IsNullOrWhiteSpace(session)) return null;
            return new ProviderEvent(id, type, session, Str("paymentMethod"), Str("reason"));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Lower-case hex HMAC-SHA256 of the body.</summary>
    public static string Sign(string secret, string body) =>
        Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(body))).ToLowerInvariant();
}
