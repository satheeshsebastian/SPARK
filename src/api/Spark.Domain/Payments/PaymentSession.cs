using System.Text.RegularExpressions;

namespace Spark.Domain.Payments;

/// <summary>Where a hosted payment session is: waiting on the provider, paid and order finalized, failed or abandoned.</summary>
public static class PaymentStatus
{
    public const string Pending = "PENDING";
    public const string Confirmed = "CONFIRMED";
    public const string Failed = "FAILED";
    public const string Abandoned = "ABANDONED";
}

/// <summary>How the customer pays (AC-072).</summary>
public static class PayModes
{
    public const string Full = "FULL";
    public const string Installments = "INSTALLMENTS";
}

/// <summary>
/// One hosted-payment checkout session and, once the provider's signed webhook confirms payment, the finalized order (UC-013; AC-069..AC-074).
/// The platform never receives card data: it only keeps the provider's session id, the provider event id (idempotency) and, for installments,
/// the provider's saved payment-method token. The order snapshot is written when the session is created and has no update path; the order
/// only counts as final once <see cref="Status"/> is CONFIRMED.
/// </summary>
public sealed partial class PaymentSession
{
    public const string Currency = "USD";
    public const int MaxCadenceLength = 30;

    private PaymentSession() { }

    public Guid Id { get; private set; }
    public Guid AccountId { get; private set; }
    public Guid ValidationId { get; private set; }
    /// <summary>FULL or INSTALLMENTS.</summary>
    public string PayMode { get; private set; } = PayModes.Full;
    public string? Cadence { get; private set; }
    public bool AutoRenewOptIn { get; private set; }
    /// <summary>1 for pay-in-full, otherwise the number of installments in the schedule.</summary>
    public int InstallmentCount { get; private set; } = 1;
    /// <summary>Charged now: the total for FULL, the first installment for INSTALLMENTS (minor units, USD).</summary>
    public long AmountDueNowMinor { get; private set; }
    public long TotalMinor { get; private set; }
    public string Status { get; private set; } = PaymentStatus.Pending;
    public string ProviderSessionId { get; private set; } = "";
    /// <summary>Id of the last provider event applied; a repeat of it changes nothing.</summary>
    public string? LastEventId { get; private set; }
    public DateTimeOffset CreatedUtc { get; private set; }
    public DateTimeOffset ExpiresUtc { get; private set; }
    /// <summary>When the capacity held for the checkout was released after a failed or abandoned payment (AC-070).</summary>
    public DateTimeOffset? HoldReleasedUtc { get; private set; }
    public DateTimeOffset? CompletedUtc { get; private set; }
    public string? FailureReason { get; private set; }
    public string? OrderNumber { get; private set; }
    /// <summary>Provider token of the saved payment method (installments only). Never a card number.</summary>
    public string? PaymentMethodToken { get; private set; }
    public DateTimeOffset? ReceiptSentUtc { get; private set; }
    /// <summary>JSON of the immutable <c>OrderSnapshot</c>; set once at creation and never updated.</summary>
    public string SnapshotJson { get; private set; } = "{}";

    public bool IsHeld => Status == PaymentStatus.Pending;

    [GeneratedRegex("^pm_[A-Za-z0-9_]{4,120}$")]
    private static partial Regex TokenPattern();

    /// <summary>True for a provider payment-method token such as <c>pm_abc123</c>; anything else (e.g. digits that look like a card) is refused.</summary>
    public static bool IsValidToken(string? token) => token is not null && TokenPattern().IsMatch(token);

    public static PaymentSession Create(
        Guid id, Guid accountId, Guid validationId, string payMode, string? cadence, bool autoRenewOptIn, int installmentCount, long amountDueNowMinor,
        long totalMinor, string providerSessionId, string snapshotJson, DateTimeOffset now, TimeSpan lifetime)
    {
        if (id == Guid.Empty || accountId == Guid.Empty || validationId == Guid.Empty) throw new ArgumentException("Id, account and validation are required.");
        if (payMode is not (PayModes.Full or PayModes.Installments)) throw new ArgumentException("Pay mode must be FULL or INSTALLMENTS.", nameof(payMode));
        ArgumentException.ThrowIfNullOrWhiteSpace(providerSessionId);
        ArgumentException.ThrowIfNullOrWhiteSpace(snapshotJson);
        if (amountDueNowMinor < 0 || totalMinor < 0 || installmentCount < 1) throw new ArgumentOutOfRangeException(nameof(amountDueNowMinor));
        return new PaymentSession
        {
            Id = id, AccountId = accountId, ValidationId = validationId, PayMode = payMode, Cadence = cadence, AutoRenewOptIn = autoRenewOptIn,
            InstallmentCount = installmentCount, AmountDueNowMinor = amountDueNowMinor, TotalMinor = totalMinor, ProviderSessionId = providerSessionId,
            SnapshotJson = snapshotJson, CreatedUtc = now, ExpiresUtc = now + lifetime, Status = PaymentStatus.Pending,
        };
    }

    /// <summary>The provider confirmed payment: the order is CONFIRMED (one payment, or after the first installment, AC-072).</summary>
    public void Confirm(string eventId, string? paymentMethodToken, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventId);
        if (Status != PaymentStatus.Pending) throw new InvalidOperationException("Only a pending payment can be confirmed.");
        if (PayMode == PayModes.Installments && !IsValidToken(paymentMethodToken))
            throw new ArgumentException("Installments need the provider's payment-method token.", nameof(paymentMethodToken));
        Status = PaymentStatus.Confirmed;
        LastEventId = eventId;
        PaymentMethodToken = PayMode == PayModes.Installments ? paymentMethodToken : null;
        OrderNumber = "SP-" + Id.ToString("N")[..8].ToUpperInvariant();
        CompletedUtc = now;
    }

    /// <summary>The provider reported a failed payment: no order is finalized and the held capacity is released (AC-070).</summary>
    public void Fail(string eventId, string? reason, DateTimeOffset now) => Close(PaymentStatus.Failed, eventId, reason, now);

    /// <summary>The customer cancelled or the session expired: no order, hold released (AC-070).</summary>
    public void Abandon(string eventId, DateTimeOffset now) => Close(PaymentStatus.Abandoned, eventId, null, now);

    /// <summary>Marks the receipt as emailed.</summary>
    public void MarkReceiptSent(DateTimeOffset now) => ReceiptSentUtc ??= now;

    private void Close(string status, string eventId, string? reason, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventId);
        if (Status != PaymentStatus.Pending) throw new InvalidOperationException("Only a pending payment can be closed.");
        Status = status;
        LastEventId = eventId;
        FailureReason = reason is { Length: > 200 } ? reason[..200] : reason;
        HoldReleasedUtc = now;
        CompletedUtc = now;
    }
}
