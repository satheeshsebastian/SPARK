using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Spark.Domain.Assistant;

namespace Spark.Application.Assistant;

/// <summary>
/// Azure OpenAI settings (Q14). Read from the environment (<c>AzureOpenAI__Endpoint</c>, <c>AzureOpenAI__Deployment</c>, <c>AzureOpenAI__ApiKey</c>), the same
/// names the host's configuration binds, so the key stays outside source control. Without all three the assistant uses the deterministic model.
/// </summary>
public sealed record AzureOpenAiOptions(string? Endpoint, string? Deployment, string? ApiKey, string ApiVersion = "2024-06-01")
{
    public bool IsConfigured =>
        Uri.TryCreate(Endpoint, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
        && !string.IsNullOrWhiteSpace(Deployment) && !string.IsNullOrWhiteSpace(ApiKey);

    public static AzureOpenAiOptions FromEnvironment() => new(
        Environment.GetEnvironmentVariable("AzureOpenAI__Endpoint"),
        Environment.GetEnvironmentVariable("AzureOpenAI__Deployment"),
        Environment.GetEnvironmentVariable("AzureOpenAI__ApiKey"));
}

/// <summary>Exactly what leaves the platform for one model call: a fixed instruction and the scrubbed customer text with the platform's facts.</summary>
public sealed record ChatCompletionRequest(string System, string User);

/// <summary>The transport to the model provider. Production talks to Azure OpenAI; tests substitute a recorded fake (AC-086).</summary>
public interface IChatCompletionClient
{
    /// <summary>The model's text, or null when it produced none.</summary>
    Task<string?> CompleteAsync(ChatCompletionRequest request, CancellationToken ct = default);
}

/// <summary>Azure OpenAI chat-completions over HTTPS with the API key in a header; the key and the request body are never logged.</summary>
public sealed class AzureOpenAiChatCompletionClient(HttpClient http, AzureOpenAiOptions options) : IChatCompletionClient
{
    public async Task<string?> CompleteAsync(ChatCompletionRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!options.IsConfigured) return null;
        var url = $"{options.Endpoint!.TrimEnd('/')}/openai/deployments/{Uri.EscapeDataString(options.Deployment!)}/chat/completions?api-version={Uri.EscapeDataString(options.ApiVersion)}";
        var body = JsonSerializer.Serialize(new
        {
            messages = new[] { new { role = "system", content = request.System }, new { role = "user", content = request.User } },
            temperature = 0.2,
            max_tokens = 400,
        });
        using var message = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(body, Encoding.UTF8, new MediaTypeHeaderValue("application/json")) };
        message.Headers.Add("api-key", options.ApiKey);
        using var response = await http.SendAsync(message, ct);
        response.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        return doc.RootElement.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0
            && choices[0].TryGetProperty("message", out var m) && m.TryGetProperty("content", out var c) ? c.GetString() : null;
    }
}

/// <summary>
/// The <see cref="IChatModel"/> adapter for Azure OpenAI (AC-086, ADR-004). The structured result (suggestion, price, cart action) always comes from the
/// inner model working through the server-side tools; the language model only words the reply. Customer text is scrubbed of card numbers, emails, phone
/// numbers and street addresses before it is used, and only the scrubbed text plus the reply facts are sent. A provider failure, an empty answer or an
/// answer that asks for card data falls back to the inner model's own text.
/// </summary>
public sealed class AzureOpenAiChatModel(IChatModel inner, IChatCompletionClient client) : IChatModel
{
    public const string SystemPrompt =
        "You are the SPARK seasonal decorating assistant. Reword the draft reply in a warm, brief way. Keep every price, package name, room count and tier exactly as given. "
        + "Never ask for card numbers, passwords, email addresses, phone numbers or home addresses. You cannot place orders, take payments or change prices; "
        + "to buy, the customer uses the secure checkout page. Output only the reply text.";

    public async Task<ChatModelReply> RespondAsync(ChatModelInput input, IAssistantTools tools, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(tools);
        var scrubbed = AssistantGuard.ScrubForModel(input.Text);
        var reply = await inner.RespondAsync(input with { Text = scrubbed }, tools, ct);

        string? worded;
        try
        {
            worded = await client.CompleteAsync(
                new ChatCompletionRequest(SystemPrompt, $"Customer said: {scrubbed}\nDraft reply: {AssistantGuard.ScrubForModel(reply.Text)}"), ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException or InvalidOperationException && !ct.IsCancellationRequested)
        {
            return reply;
        }
        var clean = AssistantGuard.ScrubForModel(worded);
        return clean.Length == 0 || AssistantGuard.RequestsCardData(clean) ? reply : reply with { Text = clean };
    }
}
