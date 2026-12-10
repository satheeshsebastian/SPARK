using System.Text.RegularExpressions;

namespace Spark.Domain.Assistant;

/// <summary>Why the assistant passes a conversation to staff (AC-085).</summary>
public enum HandoffReason { CustomQuote, PaymentIssue, Unresolved }

/// <summary>
/// The assistant's guardrails as pure rules (UC-015, UC-016): card data is never accepted or sent anywhere (AC-084), the model call carries no
/// card data or unnecessary PII (AC-086), buying always goes to the normal secure checkout (AC-083) and what the assistant cannot finish goes to staff (AC-085).
/// </summary>
public static class AssistantGuard
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);
    private const RegexOptions Opts = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled;

    public const string CardWarning =
        "Please do not share card details in this chat. I will never ask for them. You pay only on the secure checkout page, which a payment provider hosts.";

    public const string CheckoutPath = "/checkout";

    private static readonly Regex Email = new(@"[A-Z0-9._%+\-]+@[A-Z0-9.\-]+\.[A-Z]{2,}", Opts, Timeout);
    private static readonly Regex Phone = new(@"(?<![\d$])(?:\+?1[ .\-]?)?\(?\d{3}\)?[ .\-]?\d{3}[ .\-]?\d{4}(?!\d)", Opts, Timeout);
    private static readonly Regex Street = new(
        @"\b\d{1,6}\s+(?:[A-Z0-9.'\-]+\s+){1,4}(?:St|Street|Ave|Avenue|Rd|Road|Blvd|Boulevard|Ln|Lane|Dr|Drive|Ct|Court|Way|Pl|Place|Pkwy|Parkway|Hwy|Highway|Cir|Circle|Ter|Terrace)\b\.?",
        Opts, Timeout);

    private static readonly Regex Buy = new(
        @"\b(buy|checkout|check\s*out|purchase|pay\s+for\s+(it|this|that|my)|place\s+(the|my)\s+order|complete\s+(the|my)\s+order|order\s+(it|this|that)\s+now|i'?m\s+ready\s+to\s+(order|pay))\b",
        Opts, Timeout);
    private static readonly Regex AddWord = new(@"\badd\b", Opts, Timeout);

    private static readonly Regex Payment = new(
        @"\b(payment|paid|pay|charged?|billing|refund|invoice|installment|card)\b[^.?!]{0,60}\b(fail(ed|s|ing)?|declin\w*|issue|problem|error|wrong|twice|double|rejected|not\s+work\w*|didn'?t\s+work|stuck)\b"
        + @"|\b(fail(ed|s|ing)?|declin\w*|problem\s+with|issue\s+with|error\s+with|double|twice)\b[^.?!]{0,40}\b(payment|charge|charged|billing|refund|invoice|installment)\b",
        Opts, Timeout);
    private static readonly Regex Quote = new(@"\b(custom|bespoke|specialty)\b|\bquote\b|\b\d{1,2}\s*[- ]?\s*(ft|foot|feet)\b", Opts, Timeout);
    private static readonly Regex Human = new(
        @"\b(talk|speak|chat|connect|transfer)\b[^.?!]{0,30}\b(person|human|staff|someone|agent|team|representative|manager)\b|\b(human|real\s+person|representative)\b",
        Opts, Timeout);
    private static readonly Regex CardRequest = new(
        @"\b(send|share|give|enter|provide|type|tell|confirm|read)\b[^.?!]{0,30}\b(your|the)\s+(credit\s+|debit\s+)?card\b|\bwhat('?s|\s+is)\s+your\s+(credit\s+|debit\s+)?card\b|\b(cvv|cvc|security\s+code)\b",
        Opts, Timeout);

    /// <summary>True when the text holds a card-number pattern, raw or already replaced by the redaction marker.</summary>
    public static bool ContainsCardData(string? text) =>
        !string.IsNullOrEmpty(text) && (text.Contains("[card number removed]", StringComparison.Ordinal) || AssistantMessage.Redact(text) != text);

    /// <summary>
    /// The only text a model provider may see: card numbers, emails, phone numbers and street addresses are replaced. Names, home details and
    /// anything else the customer typed on purpose are not added to the request by this platform (AC-086).
    /// </summary>
    public static string ScrubForModel(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var t = AssistantMessage.Redact(text);
        t = Email.Replace(t, "[email removed]");
        t = Phone.Replace(t, "[phone removed]");
        t = Street.Replace(t, "[address removed]");
        return t.Trim();
    }

    /// <summary>True when the customer wants to buy; the answer is the final cart and a link to the normal checkout, never an order (AC-083).</summary>
    public static bool IsBuyIntent(string? text) => !string.IsNullOrWhiteSpace(text) && Buy.IsMatch(text) && !AddWord.IsMatch(text);

    /// <summary>The hand-off reason when the text is a payment issue, a custom quote or a request for a person; null otherwise (AC-085).</summary>
    public static HandoffReason? ClassifyHandoff(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        if (Payment.IsMatch(text)) return HandoffReason.PaymentIssue;
        if (Quote.IsMatch(text)) return HandoffReason.CustomQuote;
        if (Human.IsMatch(text)) return HandoffReason.Unresolved;
        return null;
    }

    /// <summary>True when a model's text would ask the customer for card data; such text is never shown (AC-084).</summary>
    public static bool RequestsCardData(string? text) => !string.IsNullOrEmpty(text) && CardRequest.IsMatch(text);

    public static string Code(HandoffReason r) => r switch { HandoffReason.CustomQuote => "QUOTE", HandoffReason.PaymentIssue => "PAYMENT", _ => "OTHER" };

    public static string Label(string code) => code switch { "QUOTE" => "Custom quote", "PAYMENT" => "Payment issue", _ => "Unresolved request" };

    public static string HandoffReply(HandoffReason r) => r switch
    {
        HandoffReason.PaymentIssue => "I cannot look into payments, so our team needs to take this. Choose Talk to a person and I will send them a summary of our chat.",
        HandoffReason.CustomQuote => "A custom quote needs our team. Choose Talk to a person and I will send them a summary of our chat so they can reply with a price.",
        _ => "I cannot finish that myself. Choose Talk to a person and I will send our team a summary of our chat.",
    };
}

/// <summary>
/// A conversation the assistant could not finish, queued for the staff of the customer's location with a summary (AC-085). The summary is built from
/// the already redacted transcript, so it never holds card data.
/// </summary>
public sealed class AssistantHandoff
{
    public const int MaxNoteLength = 500;
    public const int MaxSummaryLength = 1500;
    public const string OpenStatus = "OPEN";

    private AssistantHandoff() { }

    public Guid Id { get; private set; }
    public string Reference { get; private set; } = "";
    public Guid? SessionId { get; private set; }
    public Guid AccountId { get; private set; }
    public string CustomerName { get; private set; } = "";
    public Guid? LocationId { get; private set; }
    public string? LocationName { get; private set; }
    public string Reason { get; private set; } = "";
    public string Summary { get; private set; } = "";
    public string? Note { get; private set; }
    public string Status { get; private set; } = OpenStatus;
    public DateTimeOffset CreatedUtc { get; private set; }

    /// <summary>Field error for the optional note; null when valid.</summary>
    public static string? ValidateNote(string? note) =>
        note is not null && note.Trim().Length > MaxNoteLength ? $"Use at most {MaxNoteLength} characters." : null;

    public static AssistantHandoff Create(
        Guid accountId, Guid? sessionId, string customerName, Guid? locationId, string? locationName, HandoffReason reason, string summary, string? note, DateTimeOffset now)
    {
        if (accountId == Guid.Empty) throw new ArgumentException("Account is required.", nameof(accountId));
        var id = Guid.NewGuid();
        var cleanSummary = AssistantMessage.Redact(summary).Trim();
        var cleanNote = string.IsNullOrWhiteSpace(note) ? null : AssistantMessage.Redact(note).Trim();
        return new AssistantHandoff
        {
            Id = id, Reference = "HO-" + id.ToString("N")[..6].ToUpperInvariant(), SessionId = sessionId, AccountId = accountId,
            CustomerName = string.IsNullOrWhiteSpace(customerName) ? "Customer" : customerName.Trim(),
            LocationId = locationId, LocationName = locationName, Reason = AssistantGuard.Code(reason),
            Summary = cleanSummary.Length > MaxSummaryLength ? cleanSummary[..MaxSummaryLength] : cleanSummary,
            Note = cleanNote is { Length: > MaxNoteLength } ? cleanNote[..MaxNoteLength] : cleanNote,
            CreatedUtc = now,
        };
    }
}
