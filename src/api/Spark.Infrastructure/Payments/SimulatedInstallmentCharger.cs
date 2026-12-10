using Microsoft.Extensions.Logging;
using Spark.Application;
using Spark.Application.Payments;

namespace Spark.Infrastructure.Payments;

/// <summary>
/// Stand-in for the provider's off-session charge of a saved payment method, until a real provider is contracted (it replaces this class by
/// implementing <see cref="IInstallmentCharger"/>). The simulated provider declines a token ending in <c>_declined</c> and accepts every other one.
/// Only the installment key is logged, never the token.
/// </summary>
public sealed class SimulatedInstallmentCharger(ILogger<SimulatedInstallmentCharger> logger) : IInstallmentCharger, IApplicationService
{
    public const string DeclinedSuffix = "_declined";

    public Task<InstallmentChargeResult> ChargeAsync(InstallmentChargeRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var declined = request.PaymentMethodToken.EndsWith(DeclinedSuffix, StringComparison.Ordinal);
        logger.LogInformation("Simulated installment charge {Key} {Outcome}.", request.IdempotencyKey, declined ? "declined" : "succeeded");
        return Task.FromResult(declined ? new InstallmentChargeResult(false, "The provider declined the payment.") : new InstallmentChargeResult(true));
    }
}

/// <summary>
/// Past-due email sender until an email service is wired in: it records only that a notice was sent for an order number. The address, name and
/// amount are never written to the log.
/// </summary>
public sealed class LoggingInstallmentNotifier(ILogger<LoggingInstallmentNotifier> logger) : IInstallmentNotifier, IApplicationService
{
    public Task<bool> SendPastDueAsync(PastDueNotice notice, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(notice);
        logger.LogInformation("Past-due notice sent for order {OrderNumber}, installment {Sequence} of {Count}.", notice.OrderNumber, notice.Sequence, notice.InstallmentCount);
        return Task.FromResult(true);
    }
}
