namespace Spark.Domain.Orders;

/// <summary>Kinds of customer request on an order (contract orders v2).</summary>
public static class ChangeRequestTypes
{
    public const string Change = "CHANGE";
    public const string Cancel = "CANCEL";
}

/// <summary>Where a change request is: OPEN until staff decide it (decisions belong to the staff review story).</summary>
public static class ChangeRequestStatus
{
    public const string Open = "OPEN";
    public const string Approved = "APPROVED";
    public const string Denied = "DENIED";
}

/// <summary>
/// A customer's request to change or cancel an order (UC-014, AC-079). Creating one never touches the order: the order stays as it is until staff
/// approve. It carries the order's location so it shows in that location's staff queue.
/// </summary>
public sealed class ChangeRequest
{
    public const int MaxReasonLength = 1000;

    private ChangeRequest() { }

    public Guid Id { get; private set; }
    /// <summary>Customer-facing reference such as <c>CR-1A2B3C4D</c>.</summary>
    public string Number { get; private set; } = "";
    public Guid OrderId { get; private set; }
    public Guid AccountId { get; private set; }
    /// <summary>The location that serves the order; null only when the customer's home has no resolved location.</summary>
    public Guid? LocationId { get; private set; }
    public string Type { get; private set; } = ChangeRequestTypes.Change;
    public string Reason { get; private set; } = "";
    public DateOnly? RequestedDate { get; private set; }
    public string Status { get; private set; } = ChangeRequestStatus.Open;
    public DateTimeOffset CreatedUtc { get; private set; }

    public static bool IsValidType(string? type) => type is ChangeRequestTypes.Change or ChangeRequestTypes.Cancel;

    /// <summary>A new OPEN request. The reason is required so staff know what to change.</summary>
    public static ChangeRequest Create(Guid id, Guid orderId, Guid accountId, Guid? locationId, string type, string reason, DateOnly? requestedDate, DateTimeOffset now)
    {
        if (id == Guid.Empty || orderId == Guid.Empty || accountId == Guid.Empty) throw new ArgumentException("Id, order and account are required.");
        if (!IsValidType(type)) throw new ArgumentException("Type must be CHANGE or CANCEL.", nameof(type));
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (reason.Length > MaxReasonLength) throw new ArgumentException("Reason is too long.", nameof(reason));
        return new ChangeRequest
        {
            Id = id, Number = "CR-" + id.ToString("N")[..8].ToUpperInvariant(), OrderId = orderId, AccountId = accountId, LocationId = locationId,
            Type = type, Reason = reason.Trim(), RequestedDate = requestedDate, Status = ChangeRequestStatus.Open, CreatedUtc = now,
        };
    }
}
