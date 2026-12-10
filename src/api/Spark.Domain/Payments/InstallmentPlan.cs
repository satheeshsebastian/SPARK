namespace Spark.Domain.Payments;

/// <summary>Where one installment of a plan is (AC-112).</summary>
public static class InstallmentStatus
{
    public const string Scheduled = "SCHEDULED";
    public const string Paid = "PAID";
    public const string PastDue = "PAST_DUE";
}

/// <summary>The version of the renewal terms a customer consents to (AC-111). Stored with the consent timestamp.</summary>
public static class RenewalConsentTerms
{
    public const string Version = "2026-12";
}

/// <summary>A group of cart lines that is serviced in one season of one year, with the weight used to share the order total.</summary>
public sealed record SeasonWeight(string Season, int Year, long Weight);

/// <summary>One installment as planned, before it is stored.</summary>
public sealed record PlannedInstallment(int Sequence, string Label, string Season, int Year, long AmountMinor, DateOnly DueDate);

/// <summary>
/// Builds the installment schedule of a multi-season or multi-year order (AC-110). Amounts include tax and add up to the order total exactly;
/// the rounding remainder goes to the first installment; the first installment is due when the order is placed and every later one is due
/// <see cref="DueLeadDays"/> days before its service season starts.
/// </summary>
public static class InstallmentSchedule
{
    /// <summary>How many days before a season starts its installment is due.</summary>
    public const int DueLeadDays = 14;

    private static readonly string[] SeasonOrder = ["Spring", "Summer", "Fall", "Christmas"];

    /// <summary>First day of service of a season. Unknown season names count from 1 January so they are never charged late.</summary>
    public static DateOnly SeasonStart(string season, int year) => season switch
    {
        "Spring" => new DateOnly(year, 3, 15),
        "Summer" => new DateOnly(year, 6, 15),
        "Fall" => new DateOnly(year, 9, 15),
        "Christmas" => new DateOnly(year, 12, 1),
        _ => new DateOnly(year, 1, 1),
    };

    /// <summary>Splits <paramref name="total"/> in proportion to the weights; the remainder after rounding down goes to the first part.</summary>
    public static long[] Split(long total, IReadOnlyList<long> weights)
    {
        ArgumentNullException.ThrowIfNull(weights);
        if (total < 0) throw new ArgumentOutOfRangeException(nameof(total), "The total cannot be negative.");
        var result = new long[weights.Count];
        if (weights.Count == 0) return result;
        var sum = weights.Sum();
        long given = 0;
        for (var i = 0; i < weights.Count; i++)
        {
            result[i] = sum > 0 ? (long)((System.Numerics.BigInteger)total * weights[i] / sum) : total / weights.Count;
            given += result[i];
        }
        result[0] += total - given;
        return result;
    }

    public static IReadOnlyList<PlannedInstallment> Build(IReadOnlyList<SeasonWeight> weights, long total, DateOnly orderDate)
    {
        ArgumentNullException.ThrowIfNull(weights);
        if (weights.Any(w => w.Weight < 0)) throw new ArgumentOutOfRangeException(nameof(weights), "Weights cannot be negative.");
        var groups = weights.GroupBy(w => (w.Season, w.Year))
            .OrderBy(g => g.Key.Year).ThenBy(g => Math.Max(Array.IndexOf(SeasonOrder, g.Key.Season), 0)).ToList();
        var amounts = Split(total, groups.Select(g => g.Sum(x => x.Weight)).ToList());
        var list = new List<PlannedInstallment>();
        var previous = orderDate;
        for (var i = 0; i < groups.Count; i++)
        {
            var (season, year) = groups[i].Key;
            var due = i == 0 ? orderDate : Max(orderDate, SeasonStart(season, year).AddDays(-DueLeadDays));
            due = Max(due, previous);
            previous = due;
            list.Add(new PlannedInstallment(i + 1, $"{season} {year}", season, year, amounts[i], due));
        }
        return list;
    }

    private static DateOnly Max(DateOnly a, DateOnly b) => a >= b ? a : b;
}

/// <summary>One installment of a plan. Status moves SCHEDULED -> PAID, or SCHEDULED -> PAST_DUE when the charge fails; an order is never cancelled for it.</summary>
public sealed class Installment
{
    public const int MaxReasonLength = 200;

    private Installment() { }

    public Guid Id { get; private set; }
    public Guid PlanId { get; private set; }
    public int Sequence { get; private set; }
    public string Label { get; private set; } = "";
    public string Season { get; private set; } = "";
    public int Year { get; private set; }
    public long AmountMinor { get; private set; }
    public DateOnly DueDate { get; private set; }
    public string Status { get; private set; } = InstallmentStatus.Scheduled;
    public DateTimeOffset? PaidUtc { get; private set; }
    public DateTimeOffset? FailedUtc { get; private set; }
    public string? FailureReason { get; private set; }

    internal static Installment Create(Guid planId, PlannedInstallment p, bool paid, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(), PlanId = planId, Sequence = p.Sequence, Label = p.Label, Season = p.Season, Year = p.Year, AmountMinor = p.AmountMinor,
        DueDate = p.DueDate, Status = paid ? InstallmentStatus.Paid : InstallmentStatus.Scheduled, PaidUtc = paid ? now : null,
    };

    public void MarkPaid(DateTimeOffset now)
    {
        if (Status == InstallmentStatus.Paid) throw new InvalidOperationException("The installment is already paid.");
        Status = InstallmentStatus.Paid;
        PaidUtc = now;
        FailureReason = null;
    }

    public void MarkPastDue(string? reason, DateTimeOffset now)
    {
        if (Status != InstallmentStatus.Scheduled) throw new InvalidOperationException("Only a scheduled installment can become past due.");
        Status = InstallmentStatus.PastDue;
        FailedUtc = now;
        FailureReason = reason is { Length: > MaxReasonLength } ? reason[..MaxReasonLength] : reason;
    }
}

/// <summary>
/// The installment plan of a confirmed INSTALLMENTS order (UC-028; AC-110..AC-112): the schedule, the provider's saved payment-method token
/// (never card data) and the opt-in auto-renew consent. Consent is stored with a timestamp and the terms version; without the tick there is
/// none and no renewal exists. The customer can revoke it at any time.
/// </summary>
public sealed class InstallmentPlan
{
    public const int MaxTokenLength = 130;

    private readonly List<Installment> _installments = [];

    private InstallmentPlan() { }

    public Guid Id { get; private set; }
    public Guid AccountId { get; private set; }
    /// <summary>The payment session id of the confirmed order.</summary>
    public Guid OrderId { get; private set; }
    public string OrderNumber { get; private set; } = "";
    public long TotalMinor { get; private set; }
    /// <summary>Provider token used for later charges. Never exposed.</summary>
    public string PaymentMethodToken { get; private set; } = "";
    public DateTimeOffset CreatedUtc { get; private set; }
    public bool AutoRenewOptIn { get; private set; }
    public DateTimeOffset? ConsentUtc { get; private set; }
    public string? ConsentTermsVersion { get; private set; }
    public DateTimeOffset? RevokedUtc { get; private set; }

    public IReadOnlyList<Installment> Installments => _installments;

    /// <summary>True while the customer's consent stands: opted in and not revoked.</summary>
    public bool RenewalActive => AutoRenewOptIn && RevokedUtc is null;

    public static InstallmentPlan Create(
        Guid accountId, Guid orderId, string orderNumber, string paymentMethodToken, long totalMinor, IReadOnlyList<PlannedInstallment> schedule,
        bool autoRenewOptIn, DateTimeOffset confirmedUtc)
    {
        if (accountId == Guid.Empty || orderId == Guid.Empty) throw new ArgumentException("Account and order are required.");
        ArgumentException.ThrowIfNullOrWhiteSpace(orderNumber);
        if (!PaymentSession.IsValidToken(paymentMethodToken)) throw new ArgumentException("A provider payment-method token is required.", nameof(paymentMethodToken));
        ArgumentNullException.ThrowIfNull(schedule);
        if (schedule.Count == 0) throw new ArgumentException("A plan needs at least one installment.", nameof(schedule));
        if (schedule.Sum(s => s.AmountMinor) != totalMinor) throw new ArgumentException("Installments must add up to the order total.", nameof(schedule));
        var plan = new InstallmentPlan
        {
            Id = Guid.NewGuid(), AccountId = accountId, OrderId = orderId, OrderNumber = orderNumber, PaymentMethodToken = paymentMethodToken,
            TotalMinor = totalMinor, CreatedUtc = confirmedUtc,
        };
        // The first installment was charged on the hosted page; its payment is what confirmed the order.
        foreach (var s in schedule) plan._installments.Add(Installment.Create(plan.Id, s, s.Sequence == 1, confirmedUtc));
        if (autoRenewOptIn) plan.OptIn(RenewalConsentTerms.Version, confirmedUtc);
        return plan;
    }

    /// <summary>Records consent to auto-renew: timestamp and terms version (AC-111). The terms version must be the one currently shown.</summary>
    public void OptIn(string termsVersion, DateTimeOffset now)
    {
        if (termsVersion != RenewalConsentTerms.Version) throw new ArgumentException("The renewal terms version is not current.", nameof(termsVersion));
        AutoRenewOptIn = true;
        ConsentUtc = now;
        ConsentTermsVersion = termsVersion;
        RevokedUtc = null;
    }

    /// <summary>Revokes consent; no renewal will be charged. The current schedule is unchanged.</summary>
    public void Revoke(DateTimeOffset now)
    {
        if (!RenewalActive) return;
        RevokedUtc = now;
    }

    /// <summary>The next installment not yet paid, if any.</summary>
    public Installment? Next => _installments.Where(i => i.Status != InstallmentStatus.Paid).OrderBy(i => i.Sequence).FirstOrDefault();
}

/// <summary>A staff queue entry for a failed installment, scoped to the location of the order (AC-112). It is informational: the order stays active.</summary>
public sealed class PastDueItem
{
    private PastDueItem() { }

    public Guid Id { get; private set; }
    public Guid InstallmentId { get; private set; }
    public Guid PlanId { get; private set; }
    public Guid OrderId { get; private set; }
    public string OrderNumber { get; private set; } = "";
    public string CustomerName { get; private set; } = "";
    /// <summary>Location of the order; null when none serves the home (visible to Central Admin only).</summary>
    public Guid? LocationId { get; private set; }
    public int Sequence { get; private set; }
    public int InstallmentCount { get; private set; }
    public long AmountMinor { get; private set; }
    public DateOnly DueDate { get; private set; }
    public bool CustomerEmailed { get; private set; }
    public DateTimeOffset CreatedUtc { get; private set; }

    public static PastDueItem Create(
        Installment installment, InstallmentPlan plan, string customerName, Guid? locationId, bool customerEmailed, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(installment);
        ArgumentNullException.ThrowIfNull(plan);
        return new PastDueItem
        {
            Id = Guid.NewGuid(), InstallmentId = installment.Id, PlanId = plan.Id, OrderId = plan.OrderId, OrderNumber = plan.OrderNumber,
            CustomerName = customerName, LocationId = locationId, Sequence = installment.Sequence, InstallmentCount = plan.Installments.Count,
            AmountMinor = installment.AmountMinor, DueDate = installment.DueDate, CustomerEmailed = customerEmailed, CreatedUtc = now,
        };
    }
}
