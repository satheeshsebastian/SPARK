using Microsoft.Extensions.Logging;
using Spark.Application;
using Spark.Application.Payments;

namespace Spark.Infrastructure.Payments;

/// <summary>
/// Receipt sender until an email service is wired in: it records only that a receipt for an order number was sent. The email address,
/// name and amounts are never written to the log.
/// </summary>
public sealed class LoggingReceiptSender(ILogger<LoggingReceiptSender> logger) : IReceiptSender, IApplicationService
{
    public Task<bool> SendAsync(ReceiptMessage message, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        logger.LogInformation("Receipt with booking summary sent for order {OrderNumber} ({Lines} lines).", message.OrderNumber, message.BookingSummary.Count);
        return Task.FromResult(true);
    }
}
