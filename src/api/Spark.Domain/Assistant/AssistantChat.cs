using System.Text.RegularExpressions;

namespace Spark.Domain.Assistant;

/// <summary>
/// One chat session of a signed-in customer with the assistant (UC-015; AC-080..AC-082). The session remembers the package the assistant
/// last suggested (not yet in the cart) and the cart line it last created, so "add it" and "make it 4 rooms" refer to something concrete.
/// The cart itself is only ever changed by the cart service after an explicit instruction.
/// </summary>
public sealed class AssistantSession
{
    public const int MaxJsonLength = 4000;

    private AssistantSession() { }

    public Guid Id { get; private set; }
    public Guid AccountId { get; private set; }
    public DateTimeOffset CreatedUtc { get; private set; }
    /// <summary>The priced suggestion waiting for the customer's go-ahead, as JSON; null when there is none.</summary>
    public string? PendingSuggestionJson { get; private set; }
    /// <summary>The cart line this session added, which later edits apply to.</summary>
    public Guid? CartLineId { get; private set; }

    public static AssistantSession Start(Guid accountId, DateTimeOffset now)
    {
        if (accountId == Guid.Empty) throw new ArgumentException("Account is required.", nameof(accountId));
        return new AssistantSession { Id = Guid.NewGuid(), AccountId = accountId, CreatedUtc = now };
    }

    /// <summary>Remembers (or clears, with null) the suggestion the customer has not yet accepted.</summary>
    public void SetPending(string? suggestionJson) =>
        PendingSuggestionJson = string.IsNullOrWhiteSpace(suggestionJson) || suggestionJson.Length > MaxJsonLength ? null : suggestionJson;

    /// <summary>Remembers the cart line created by this session; the pending suggestion is consumed.</summary>
    public void SetCartLine(Guid lineId)
    {
        CartLineId = lineId;
        PendingSuggestionJson = null;
    }

    public void ClearCartLine() => CartLineId = null;
}

/// <summary>One stored message of a session. Text is stored redacted (card-number patterns removed, AC-084).</summary>
public sealed class AssistantMessage
{
    public const int MaxTextLength = 1000;
    public const string CustomerRole = "customer";
    public const string AssistantRole = "assistant";

    private static readonly Regex CardPattern = new(@"(?<!\d)(?:\d[ -]?){13,19}(?!\d)", RegexOptions.Compiled | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));

    private AssistantMessage() { }

    public Guid Id { get; private set; }
    public Guid SessionId { get; private set; }
    public string Role { get; private set; } = "";
    public string Text { get; private set; } = "";
    public string? SuggestionJson { get; private set; }
    public DateTimeOffset CreatedUtc { get; private set; }

    /// <summary>The text with anything that looks like a card number replaced, used before the model call and in transcripts.</summary>
    public static string Redact(string? text) => string.IsNullOrEmpty(text) ? "" : CardPattern.Replace(text, "[card number removed]");

    /// <summary>Field error for a customer message; null when valid.</summary>
    public static string? Validate(string? text) =>
        string.IsNullOrWhiteSpace(text) ? "Type a message."
        : text.Trim().Length > MaxTextLength ? $"Use at most {MaxTextLength} characters." : null;

    public static AssistantMessage Create(Guid sessionId, string role, string? text, string? suggestionJson, DateTimeOffset now)
    {
        var redacted = Redact(text).Trim();
        return new AssistantMessage
        {
            Id = Guid.NewGuid(), SessionId = sessionId, Role = role,
            Text = redacted.Length > MaxTextLength * 4 ? redacted[..(MaxTextLength * 4)] : redacted,
            SuggestionJson = suggestionJson, CreatedUtc = now,
        };
    }
}
