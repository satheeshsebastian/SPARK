using Spark.Domain.Locations;

namespace Spark.Domain.Operations;

/// <summary>The service status location staff set on an order; the customer sees it in order tracking (AC-091).</summary>
public static class BookingStatus
{
    public const string Confirmed = "CONFIRMED";
    public const string InProgress = "IN_PROGRESS";
    public const string Completed = "COMPLETED";

    public static readonly IReadOnlyList<string> All = [Confirmed, InProgress, Completed];

    /// <summary>The customer-facing label of a status.</summary>
    public static string Label(string status) => status switch
    {
        Confirmed => "Confirmed",
        InProgress => "In progress",
        Completed => "Completed",
        _ => status,
    };
}

/// <summary>Capacity (visits) of one service area (a ZIP of the location) on one date. It overrides the day and location defaults (AC-090).</summary>
public sealed class ServiceAreaCapacity
{
    private ServiceAreaCapacity() { }

    public Guid Id { get; private set; }
    public Guid LocationId { get; private set; }
    /// <summary>The service area: a ZIP code served by the location.</summary>
    public string PostalCode { get; private set; } = "";
    public DateOnly Date { get; private set; }
    public int Capacity { get; private set; }
    public Guid UpdatedByStaffId { get; private set; }
    public DateTimeOffset UpdatedUtc { get; private set; }

    public static ServiceAreaCapacity Create(Guid locationId, string postalCode, DateOnly date, int capacity, Guid staffId, DateTimeOffset now)
    {
        if (capacity < 0 || capacity > Location.MaxDefaultCapacity) throw new ArgumentOutOfRangeException(nameof(capacity));
        return new ServiceAreaCapacity { Id = Guid.NewGuid(), LocationId = locationId, PostalCode = postalCode, Date = date, Capacity = capacity, UpdatedByStaffId = staffId, UpdatedUtc = now };
    }

    public void Set(int capacity, Guid staffId, DateTimeOffset now)
    {
        if (capacity < 0 || capacity > Location.MaxDefaultCapacity) throw new ArgumentOutOfRangeException(nameof(capacity));
        Capacity = capacity;
        UpdatedByStaffId = staffId;
        UpdatedUtc = now;
    }
}

/// <summary>An append-only status change on an order made by staff of its location. The latest row is the current staff status.</summary>
public sealed class OrderStatusUpdate
{
    private OrderStatusUpdate() { }

    public Guid Id { get; private set; }
    public Guid OrderId { get; private set; }
    public string Status { get; private set; } = BookingStatus.Confirmed;
    public string? Note { get; private set; }
    public Guid StaffId { get; private set; }
    public DateTimeOffset AtUtc { get; private set; }

    public static OrderStatusUpdate Create(Guid orderId, string status, string? note, Guid staffId, DateTimeOffset now)
    {
        if (!BookingStatus.All.Contains(status)) throw new ArgumentOutOfRangeException(nameof(status));
        return new OrderStatusUpdate { Id = Guid.NewGuid(), OrderId = orderId, Status = status, Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(), StaffId = staffId, AtUtc = now };
    }
}

/// <summary>A refund recorded against an order (AC-092). Append-only; the order snapshot is never touched.</summary>
public sealed class OrderRefund
{
    private OrderRefund() { }

    public Guid Id { get; private set; }
    public Guid OrderId { get; private set; }
    public string OrderNumber { get; private set; } = "";
    public long AmountMinor { get; private set; }
    public string Reason { get; private set; } = "";
    public Guid StaffId { get; private set; }
    public Guid AuditEntryId { get; private set; }
    public DateTimeOffset AtUtc { get; private set; }

    public static OrderRefund Create(Guid orderId, string orderNumber, long amountMinor, string reason, Guid staffId, Guid auditEntryId, DateTimeOffset now)
    {
        if (amountMinor <= 0) throw new ArgumentOutOfRangeException(nameof(amountMinor));
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return new OrderRefund { Id = Guid.NewGuid(), OrderId = orderId, OrderNumber = orderNumber, AmountMinor = amountMinor, Reason = reason.Trim(), StaffId = staffId, AuditEntryId = auditEntryId, AtUtc = now };
    }
}

/// <summary>The price staff quoted for a specialty request. The request itself (US-017) is left unchanged.</summary>
public sealed class SpecialtyQuote
{
    private SpecialtyQuote() { }

    public Guid Id { get; private set; }
    public Guid SpecialtyRequestId { get; private set; }
    public long AmountMinor { get; private set; }
    public Guid StaffId { get; private set; }
    public DateTimeOffset AtUtc { get; private set; }

    public static SpecialtyQuote Create(Guid requestId, long amountMinor, Guid staffId, DateTimeOffset now)
    {
        if (amountMinor <= 0) throw new ArgumentOutOfRangeException(nameof(amountMinor));
        return new SpecialtyQuote { Id = Guid.NewGuid(), SpecialtyRequestId = requestId, AmountMinor = amountMinor, StaffId = staffId, AtUtc = now };
    }
}

/// <summary>Pure rules of location staff operations: capacity, status, refund validation, specialty quote references and contact masking.</summary>
public static class Booking
{
    public const int MaxNoteLength = 500;
    public const int MaxReasonLength = 300;
    public const long MaxAmountMinor = 100_000_000;

    /// <summary>How many alternative dates a blocked booking is offered.</summary>
    public const int AlternateDateCount = 3;
    public const int AlternateSearchDays = 60;

    public static IReadOnlyDictionary<string, string> ValidateCapacity(int? capacity, string? postalCode, IReadOnlyList<string> areas, DateOnly? date, DateOnly today)
    {
        var e = new Dictionary<string, string>();
        if (postalCode is null || !areas.Contains(postalCode.Trim())) e["postalCode"] = "Choose one of this location's service areas.";
        if (date is null) e["date"] = "Choose a date.";
        else if (date < today) e["date"] = "The date cannot be in the past.";
        if (capacity is null || capacity < 0 || capacity > Location.MaxDefaultCapacity)
            e["capacity"] = $"Visits available must be between 0 and {Location.MaxDefaultCapacity}.";
        return e;
    }

    public static IReadOnlyDictionary<string, string> ValidateStatus(string? status, string? note)
    {
        var e = new Dictionary<string, string>();
        if (status is null || !BookingStatus.All.Contains(status.Trim().ToUpperInvariant())) e["status"] = "Choose confirmed, in progress or completed.";
        if (note is { Length: > MaxNoteLength }) e["note"] = $"Keep the note under {MaxNoteLength} characters.";
        return e;
    }

    public static IReadOnlyDictionary<string, string> ValidateRefund(long? amountMinor, string? reason, long remainingMinor)
    {
        var e = new Dictionary<string, string>();
        if (amountMinor is null or <= 0 || amountMinor > MaxAmountMinor) e["amount"] = "Enter an amount greater than zero.";
        else if (amountMinor > remainingMinor) e["amount"] = "The amount cannot be more than what is left to refund on this order.";
        if (string.IsNullOrWhiteSpace(reason)) e["reason"] = "Please give a reason for the refund.";
        else if (reason.Trim().Length > MaxReasonLength) e["reason"] = $"Keep the reason under {MaxReasonLength} characters.";
        return e;
    }

    /// <summary>Dollars text of an amount in minor units, for audit text.</summary>
    public static string Money(long minor) => (minor / 100m).ToString("$#,##0.00", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The reference staff and customers use for a specialty request (SQ-0211 style).</summary>
    public static string QuoteRef(Guid requestId) => "SQ-" + requestId.ToString("N")[..4].ToUpperInvariant();

    /// <summary>Masks an email for staff who do not need it: <c>j***@example.com</c> (ASSUMPTION-011).</summary>
    public static string MaskEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email)) return "";
        var at = email.IndexOf('@');
        return at <= 0 ? "***" : email[0] + "***" + email[at..];
    }
}
