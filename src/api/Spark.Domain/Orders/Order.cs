namespace Spark.Domain.Orders;

/// <summary>The service status a customer sees on an order (AC-077).</summary>
public static class OrderStatus
{
    public const string Confirmed = "CONFIRMED";
    public const string ChangeRequested = "CHANGE_REQUESTED";
    public const string Completed = "COMPLETED";
}

/// <summary>
/// Order rules. An order is a payment session that reached CONFIRMED (US-022); its content is the immutable <see cref="OrderSnapshot"/>.
/// Status is derived, never stored, so there is no update path on the order.
/// </summary>
public static class Order
{
    /// <summary>Change requested while a request is open; completed once every dated line has been serviced; otherwise confirmed.</summary>
    public static string StatusOf(OrderSnapshot snapshot, bool hasOpenRequest, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (hasOpenRequest) return OrderStatus.ChangeRequested;
        var allServiced = snapshot.Lines.Count > 0 && snapshot.Lines.All(l => l.ServiceDate is { } d && d < today);
        return allServiced ? OrderStatus.Completed : OrderStatus.Confirmed;
    }
}
