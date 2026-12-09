namespace Spark.Application.Payments;

/// <summary>What the platform asks the provider for: a hosted checkout session. It carries amounts and ids only, never card data (AC-071).</summary>
public sealed record HostedSessionRequest(Guid SessionId, long AmountMinor, string Currency, string PayMode, string Description);

/// <summary>The provider's hosted session: its id and the URL of the provider-hosted page the customer is sent to.</summary>
public sealed record HostedSession(string ProviderSessionId, string HostedUrl);

/// <summary>Kinds of provider event the platform understands.</summary>
public static class ProviderEventTypes
{
    public const string PaymentSucceeded = "PAYMENT_SUCCEEDED";
    public const string PaymentFailed = "PAYMENT_FAILED";
    public const string SessionCancelled = "SESSION_CANCELLED";
    public const string SessionExpired = "SESSION_EXPIRED";
}

/// <summary>A verified provider webhook event. <c>PaymentMethodToken</c> is the provider's saved-method token, never card details.</summary>
public sealed record ProviderEvent(string EventId, string Type, string ProviderSessionId, string? PaymentMethodToken, string? FailureReason);

/// <summary>Port to the hosted payment provider (Stripe Checkout, PayPal or Adyen): creates hosted sessions and verifies signed webhooks.</summary>
public interface IPaymentProvider
{
    /// <summary>Creates the provider-hosted checkout session for an amount.</summary>
    Task<HostedSession> CreateHostedSessionAsync(HostedSessionRequest request, CancellationToken ct = default);

    /// <summary>Verifies the signature over the raw body and parses the event; null when the signature is missing or wrong or the body is not an event.</summary>
    ProviderEvent? VerifyWebhook(string rawBody, string? signature);
}

/// <summary>What is emailed after payment: a receipt with the booking summary, built from the immutable order snapshot (AC-069).</summary>
public sealed record ReceiptMessage(
    string ToEmail, string CustomerName, string OrderNumber, IReadOnlyList<string> BookingSummary, string PaymentSummary, long TotalMinor);

/// <summary>Port that emails the receipt. Returns false when it could not be sent so it is retried.</summary>
public interface IReceiptSender
{
    Task<bool> SendAsync(ReceiptMessage message, CancellationToken ct = default);
}
