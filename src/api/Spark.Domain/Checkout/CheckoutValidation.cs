namespace Spark.Domain.Checkout;

/// <summary>
/// One successful server-side checkout validation (UC-013; AC-064, AC-068). It keeps the validated order summary together with the
/// tax-service request and response as a JSON snapshot, which the order snapshot is taken from after payment. A validation is only
/// stored when every check passed (including sales tax), is never an order or a hold, and stops being usable after
/// <see cref="Window"/>.
/// </summary>
public sealed class CheckoutValidation
{
    /// <summary>How long a validation stays usable; nothing is reserved beyond it (AC-067).</summary>
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(15);

    private CheckoutValidation() { }

    public Guid Id { get; private set; }
    public Guid AccountId { get; private set; }
    public DateTimeOffset CreatedUtc { get; private set; }
    public DateTimeOffset ExpiresUtc { get; private set; }
    /// <summary>Total due in minor units (USD) at validation time.</summary>
    public long TotalMinor { get; private set; }
    /// <summary>Sales tax in minor units as returned by the tax service.</summary>
    public long TaxMinor { get; private set; }
    /// <summary>JSON of the validated summary plus the tax request and the tax response.</summary>
    public string SnapshotJson { get; private set; } = "{}";
    /// <summary>True once the customer accepted the payment schedule and renewal terms (AC-066).</summary>
    public bool ScheduleAccepted { get; private set; }

    public static CheckoutValidation Create(Guid accountId, long totalMinor, long taxMinor, string snapshotJson, bool scheduleAccepted, DateTimeOffset now)
    {
        if (accountId == Guid.Empty) throw new ArgumentException("Account is required.", nameof(accountId));
        ArgumentException.ThrowIfNullOrWhiteSpace(snapshotJson);
        if (totalMinor < 0 || taxMinor < 0) throw new ArgumentOutOfRangeException(nameof(totalMinor), "Amounts cannot be negative.");
        return new CheckoutValidation
        {
            Id = Guid.NewGuid(), AccountId = accountId, CreatedUtc = now, ExpiresUtc = now + Window,
            TotalMinor = totalMinor, TaxMinor = taxMinor, SnapshotJson = snapshotJson, ScheduleAccepted = scheduleAccepted,
        };
    }

    public bool IsExpired(DateTimeOffset now) => now >= ExpiresUtc;
}
