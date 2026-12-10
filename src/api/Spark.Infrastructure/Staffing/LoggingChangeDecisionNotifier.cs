using Microsoft.Extensions.Logging;
using Spark.Application;
using Spark.Application.Staffing;

namespace Spark.Infrastructure.Staffing;

/// <summary>
/// Decision notifier until an email service is wired in: it records only that the customer was told about a request number. The email address,
/// name and reason are never written to the log.
/// </summary>
public sealed class LoggingChangeDecisionNotifier(ILogger<LoggingChangeDecisionNotifier> logger) : IChangeDecisionNotifier, IApplicationService
{
    public Task<bool> SendAsync(ChangeDecisionMessage message, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        logger.LogInformation("Decision email sent for change request {RequestNumber} on order {OrderNumber} (approved: {Approved}).", message.RequestNumber, message.OrderNumber, message.Approved);
        return Task.FromResult(true);
    }
}
