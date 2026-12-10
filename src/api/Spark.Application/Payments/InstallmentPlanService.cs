using System.Text.Json;
using Spark.Application.Authorization;
using Spark.Application.Checkout;
using Spark.Application.Customers;
using Spark.Application.Locations;
using Spark.Application.Operations;
using Spark.Domain.Authorization;
using Spark.Domain.Customers;
using Spark.Domain.Locations;
using Spark.Domain.Orders;
using Spark.Domain.Payments;

namespace Spark.Application.Payments;

/// <summary>One payment of a schedule as shown to the customer.</summary>
public sealed record ScheduleLine(int Sequence, string Label, string Season, int Year, long AmountMinor, DateOnly DueDate);

/// <summary>One way to pay: what is due now and the complete schedule (AC-109).</summary>
public sealed record PayOptionView(string Mode, long DueNowMinor, IReadOnlyList<ScheduleLine> Schedule);

/// <summary>Both ways to pay for a validated checkout. <c>Installments</c> is null when the cart is not eligible (a single season and year).</summary>
public sealed record PaymentOptionsView(
    Guid ValidationId, long TotalMinor, bool InstallmentsEligible, PayOptionView Full, PayOptionView? Installments, string RenewalTerms, string TermsVersion);

public sealed record InstallmentLineView(int Sequence, string Label, long AmountMinor, DateOnly DueDate, string Status, DateTimeOffset? PaidUtc, string? FailureReason);

public sealed record AutoRenewView(bool OptedIn, bool Active, DateTimeOffset? ConsentUtc, string? TermsVersion, DateTimeOffset? RevokedUtc, string Terms, string CurrentTermsVersion);

/// <summary>An installment plan as its owner sees it. The saved payment method is never part of it.</summary>
public sealed record InstallmentPlanView(
    Guid Id, Guid OrderId, string OrderNumber, long TotalMinor, IReadOnlyList<InstallmentLineView> Installments, AutoRenewView AutoRenew, InstallmentLineView? PastDue);

public sealed record PastDueRow(
    Guid Id, string OrderNumber, string CustomerName, int Sequence, int InstallmentCount, long AmountMinor, int DaysLate, bool CustomerEmailed, string? LocationName);

public sealed record PastDueQueueView(string Scope, bool LocationScoped, IReadOnlyList<PastDueRow> Items);

public sealed record ChargeRunResult(int Charged, int PastDue);

public enum InstallmentOutcome { Ok, Invalid, NotFound, Forbidden, Conflict }

public sealed record InstallmentResult<T>(
    InstallmentOutcome Outcome, T? Value = default, IReadOnlyDictionary<string, string>? Errors = null, string? Code = null, string? Message = null);

/// <summary>A scheduled charge against the customer's saved provider payment method. Carries ids and amounts only, never card data.</summary>
public sealed record InstallmentChargeRequest(string PaymentMethodToken, long AmountMinor, string Currency, string IdempotencyKey);

public sealed record InstallmentChargeResult(bool Succeeded, string? FailureReason = null);

/// <summary>Port to the payment provider for off-session charges of a saved method. The idempotency key makes a repeated charge of the same installment harmless.</summary>
public interface IInstallmentCharger
{
    Task<InstallmentChargeResult> ChargeAsync(InstallmentChargeRequest request, CancellationToken ct = default);
}

/// <summary>What is emailed when a scheduled installment fails (AC-112). The saved payment method and its token are never included.</summary>
public sealed record PastDueNotice(string ToEmail, string CustomerName, string OrderNumber, int Sequence, int InstallmentCount, long AmountMinor);

/// <summary>Port that emails the customer about a failed installment. Returns false when it could not be sent.</summary>
public interface IInstallmentNotifier
{
    Task<bool> SendPastDueAsync(PastDueNotice notice, CancellationToken ct = default);
}

public interface IInstallmentPlanRepository
{
    /// <summary>Confirmed INSTALLMENTS orders that do not have a plan yet; all accounts when <paramref name="accountId"/> is null.</summary>
    Task<IReadOnlyList<PaymentSession>> ListUnplannedOrdersAsync(Guid? accountId, CancellationToken ct = default);
    Task<IReadOnlyList<InstallmentPlan>> ListByAccountAsync(Guid accountId, CancellationToken ct = default);
    Task<InstallmentPlan?> FindAsync(Guid accountId, Guid planId, CancellationToken ct = default);
    /// <summary>Plans that have a scheduled installment due on or before the date.</summary>
    Task<IReadOnlyList<InstallmentPlan>> ListDueAsync(DateOnly today, CancellationToken ct = default);
    Task AddAsync(InstallmentPlan plan, CancellationToken ct = default);
    Task SaveAsync(CancellationToken ct = default);
    Task AddPastDueAsync(PastDueItem item, CancellationToken ct = default);
    /// <summary>Queue items of the given locations; every item when <paramref name="locationIds"/> is null.</summary>
    Task<IReadOnlyList<PastDueItem>> ListPastDueAsync(IReadOnlyCollection<Guid>? locationIds, CancellationToken ct = default);
}

public interface IInstallmentPlanService
{
    /// <summary>Both ways to pay for the reviewed checkout with the complete schedule of each (AC-109, AC-110).</summary>
    Task<InstallmentResult<PaymentOptionsView>> GetOptionsAsync(Guid accountId, Guid? validationId, CancellationToken ct = default);

    /// <summary>The customer's plans; plans of newly confirmed installment orders are created first, with their consent record (AC-111).</summary>
    Task<IReadOnlyList<InstallmentPlanView>> ListAsync(Guid accountId, CancellationToken ct = default);

    /// <summary>Opts in (with the current terms version) or revokes auto-renew (AC-111).</summary>
    Task<InstallmentResult<InstallmentPlanView>> SetAutoRenewAsync(Guid accountId, Guid planId, bool? optIn, string? termsVersion, CancellationToken ct = default);

    /// <summary>The scheduled job: charges every installment that is due. A failure makes it PAST_DUE, emails the customer and queues it for staff (AC-112).</summary>
    Task<ChargeRunResult> RunDueChargesAsync(CancellationToken ct = default);

    /// <summary>Past-due installments of the staff member's locations (all locations for Central Admin).</summary>
    Task<InstallmentResult<PastDueQueueView>> ListPastDueAsync(StaffPrincipal staff, Guid? locationId, CancellationToken ct = default);
}

/// <summary>
/// Pay in full or in installments, opt-in auto-renew and failed-installment handling (UC-028; AC-109..AC-112). Installment amounts include tax and add up
/// to the order total exactly; the rounding remainder goes to the first installment and later installments are due before their season.
/// A failed scheduled charge only marks the installment PAST_DUE, emails the customer and queues it for the order's location: orders are never cancelled.
/// </summary>
public sealed class InstallmentPlanService : IInstallmentPlanService, IApplicationService
{
    public const string ValidationExpired = "VALIDATION_EXPIRED";
    public const string TermsOutdated = "TERMS_OUTDATED";
    public const string NothingScheduled = "NOTHING_SCHEDULED";
    public const string ChargeFailedReason = "The payment method could not be charged.";

    private static readonly JsonSerializerOptions NoOptions = new();

    private readonly IInstallmentPlanRepository _repo;
    private readonly ICheckoutValidationRepository _validations;
    private readonly ICustomerProfileService _profiles;
    private readonly IBookingRepository _orders;
    private readonly ILocationRepository _locations;
    private readonly IStaffRoleService _staff;
    private readonly IInstallmentCharger _charger;
    private readonly IInstallmentNotifier _notifier;
    private readonly TimeProvider _time;

    public InstallmentPlanService(
        IInstallmentPlanRepository repo, ICheckoutValidationRepository validations, ICustomerProfileService profiles, IBookingRepository orders,
        ILocationRepository locations, IStaffRoleService staff, IInstallmentCharger charger, IInstallmentNotifier notifier, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(repo);
        ArgumentNullException.ThrowIfNull(validations);
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(orders);
        ArgumentNullException.ThrowIfNull(locations);
        ArgumentNullException.ThrowIfNull(staff);
        ArgumentNullException.ThrowIfNull(charger);
        ArgumentNullException.ThrowIfNull(notifier);
        _repo = repo;
        _validations = validations;
        _profiles = profiles;
        _orders = orders;
        _locations = locations;
        _staff = staff;
        _charger = charger;
        _notifier = notifier;
        _time = time ?? TimeProvider.System;
    }

    // ---- options (AC-109, AC-110) ----

    public async Task<InstallmentResult<PaymentOptionsView>> GetOptionsAsync(Guid accountId, Guid? validationId, CancellationToken ct = default)
    {
        if (validationId is null || validationId == Guid.Empty)
            return new(InstallmentOutcome.Invalid, Errors: new Dictionary<string, string> { ["validationId"] = "Review your order before you choose how to pay." });
        var now = _time.GetUtcNow();
        if (await _validations.FindAsync(accountId, validationId.Value, ct) is not { } validation)
            return new(InstallmentOutcome.NotFound, Code: "VALIDATION_NOT_FOUND", Message: "We could not find that checkout. Review your order again.");
        if (validation.IsExpired(now))
            return new(InstallmentOutcome.Conflict, Code: ValidationExpired, Message: "Your checkout expired. Review your order again before you pay.");
        var summary = Read(validation.SnapshotJson)?.Summary;
        if (summary is null)
            return new(InstallmentOutcome.Invalid, Code: "VALIDATION_UNREADABLE", Message: "We could not read that checkout. Review your order again.");

        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var total = summary.TotalDueMinor;
        var planned = InstallmentSchedule.Build(summary.Lines.Select(l => new SeasonWeight(l.Season, l.Year, l.PriceMinor)).ToList(), total, today);
        var eligible = planned.Count > 1;
        var full = new PayOptionView(PayModes.Full, total, [new ScheduleLine(1, "Today", "", today.Year, total, today)]);
        var inst = eligible
            ? new PayOptionView(PayModes.Installments, planned[0].AmountMinor, planned.Select(p => new ScheduleLine(p.Sequence, p.Label, p.Season, p.Year, p.AmountMinor, p.DueDate)).ToList())
            : null;
        return new(InstallmentOutcome.Ok, new PaymentOptionsView(validation.Id, total, eligible, full, inst, CheckoutValidationService.RenewalTerms, RenewalConsentTerms.Version));
    }

    // ---- plans and consent (AC-111) ----

    public async Task<IReadOnlyList<InstallmentPlanView>> ListAsync(Guid accountId, CancellationToken ct = default)
    {
        await EnsurePlansAsync(accountId, ct);
        var plans = await _repo.ListByAccountAsync(accountId, ct);
        return plans.OrderByDescending(p => p.CreatedUtc).Select(ToView).ToList();
    }

    public async Task<InstallmentResult<InstallmentPlanView>> SetAutoRenewAsync(Guid accountId, Guid planId, bool? optIn, string? termsVersion, CancellationToken ct = default)
    {
        if (optIn is null)
            return new(InstallmentOutcome.Invalid, Errors: new Dictionary<string, string> { ["optIn"] = "Choose to turn auto-renew on or off." });
        await EnsurePlansAsync(accountId, ct);
        if (await _repo.FindAsync(accountId, planId, ct) is not { } plan)
            return new(InstallmentOutcome.NotFound, Code: "INSTALLMENT_PLAN_NOT_FOUND", Message: "We could not find that installment plan.");

        if (optIn == true)
        {
            if (termsVersion != RenewalConsentTerms.Version)
                return new(InstallmentOutcome.Invalid, Errors: new Dictionary<string, string> { ["termsVersion"] = "Accept the current renewal terms." }, Code: TermsOutdated);
            if (plan.Next is null)
                return new(InstallmentOutcome.Conflict, Code: NothingScheduled, Message: "Every installment of this plan is paid, so there is nothing to renew.");
            plan.OptIn(RenewalConsentTerms.Version, _time.GetUtcNow());
        }
        else
        {
            plan.Revoke(_time.GetUtcNow());
        }
        await _repo.SaveAsync(ct);
        return new(InstallmentOutcome.Ok, ToView(plan));
    }

    /// <summary>
    /// Creates the plan of every confirmed installment order that has none. The plan keeps the consent given at checkout (timestamp of the
    /// confirmation, terms version) and none when the box was not ticked, so no renewal exists without it.
    /// </summary>
    private async Task EnsurePlansAsync(Guid? accountId, CancellationToken ct)
    {
        foreach (var s in await _repo.ListUnplannedOrdersAsync(accountId, ct))
        {
            if (OrderSnapshot.FromJson(s.SnapshotJson) is not { } snapshot || s.OrderNumber is null || !PaymentSession.IsValidToken(s.PaymentMethodToken)) continue;
            var confirmed = s.CompletedUtc ?? _time.GetUtcNow();
            var weights = snapshot.Lines.Select(l => new SeasonWeight(l.Season, l.Year, l.Price.Minor)).ToList();
            var schedule = InstallmentSchedule.Build(weights, s.TotalMinor, DateOnly.FromDateTime(confirmed.UtcDateTime));
            if (schedule.Count == 0) continue;
            await _repo.AddAsync(InstallmentPlan.Create(s.AccountId, s.Id, s.OrderNumber, s.PaymentMethodToken!, s.TotalMinor, schedule, s.AutoRenewOptIn, confirmed), ct);
        }
    }

    // ---- scheduled charges (AC-112) ----

    public async Task<ChargeRunResult> RunDueChargesAsync(CancellationToken ct = default)
    {
        await EnsurePlansAsync(null, ct);
        var now = _time.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var charged = 0;
        var pastDue = 0;
        IReadOnlyList<Location>? locations = null;
        foreach (var plan in await _repo.ListDueAsync(today, ct))
        {
            foreach (var installment in plan.Installments.Where(i => i.Status == InstallmentStatus.Scheduled && i.DueDate <= today).OrderBy(i => i.Sequence).ToList())
            {
                var result = await ChargeAsync(plan, installment, ct);
                if (result.Succeeded)
                {
                    installment.MarkPaid(now);
                    await _repo.SaveAsync(ct);
                    charged++;
                    continue;
                }

                installment.MarkPastDue(result.FailureReason, now);
                locations ??= await _locations.ListAsync(ct);
                var order = await _orders.FindOrderAsync(plan.OrderId, ct);
                var profile = await _profiles.GetProfileAsync(plan.AccountId, ct);
                var emailed = await TryNotifyAsync(new PastDueNotice(profile.Email, profile.Name, plan.OrderNumber, installment.Sequence, plan.Installments.Count, installment.AmountMinor), ct);
                await _repo.AddPastDueAsync(PastDueItem.Create(installment, plan, profile.Name, order is null ? null : LocationOf(order, locations)?.Id, emailed, now), ct);
                await _repo.SaveAsync(ct);
                pastDue++;
                break; // later installments wait: the order is not cancelled, and nothing is charged after a failure
            }
        }
        return new ChargeRunResult(charged, pastDue);
    }

    private async Task<InstallmentChargeResult> ChargeAsync(InstallmentPlan plan, Installment installment, CancellationToken ct)
    {
        try
        {
            return await _charger.ChargeAsync(new InstallmentChargeRequest(plan.PaymentMethodToken, installment.AmountMinor, PaymentSession.Currency, installment.Id.ToString("N")), ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return new InstallmentChargeResult(false, ChargeFailedReason);
        }
    }

    private async Task<bool> TryNotifyAsync(PastDueNotice notice, CancellationToken ct)
    {
        try
        {
            return await _notifier.SendPastDueAsync(notice, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return false;
        }
    }

    // ---- staff queue (AC-112) ----

    public async Task<InstallmentResult<PastDueQueueView>> ListPastDueAsync(StaffPrincipal staff, Guid? locationId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(staff);
        var all = StaffPolicy.Allows(staff.Role, StaffPermission.ViewAllLocations);
        // Crew managers get no money data (AC-094), so the queue is for location admins and Central Admin.
        if (staff.Role == StaffRole.LocationCrewManager ||
            _staff.Authorize(staff, [StaffPermission.StaffAccess, StaffPermission.ViewBookings], null) != AccessDecision.Allowed ||
            (locationId is { } wanted && !all && !staff.LocationIds.Contains(wanted)))
            return new(InstallmentOutcome.Forbidden);

        IReadOnlyCollection<Guid>? scope = locationId is { } one ? [one] : all ? null : staff.LocationIds;
        var items = await _repo.ListPastDueAsync(scope, ct);
        var names = (await _locations.ListAsync(ct)).ToDictionary(l => l.Id, l => l.Name);
        var today = DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime);
        var label = locationId is { } l1 ? names.GetValueOrDefault(l1) ?? "Location"
            : all ? "All locations"
            : staff.LocationIds.Count == 1 ? names.GetValueOrDefault(staff.LocationIds[0]) ?? "My location" : "My locations";
        var rows = items.OrderByDescending(i => today.DayNumber - i.DueDate.DayNumber).ThenBy(i => i.OrderNumber, StringComparer.Ordinal)
            .Select(i => new PastDueRow(i.Id, i.OrderNumber, i.CustomerName, i.Sequence, i.InstallmentCount, i.AmountMinor,
                Math.Max(0, today.DayNumber - i.DueDate.DayNumber), i.CustomerEmailed, i.LocationId is { } id ? names.GetValueOrDefault(id) : null)).ToList();
        return new(InstallmentOutcome.Ok, new PastDueQueueView(label, !all || locationId is not null, rows));
    }

    // ---- helpers ----

    private static Location? LocationOf(OrderSource o, IReadOnlyList<Location> locations)
    {
        if (OrderSnapshot.FromJson(o.Session.SnapshotJson) is not { } snapshot) return null;
        foreach (var line in snapshot.Lines)
        {
            var home = line.HomeLabel is { } label ? o.Homes.FirstOrDefault(h => HomeName(h) == label) : null;
            if (home is not null && locations.FirstOrDefault(l => l.Active && l.PostalCodes.Contains(home.Zip)) is { } l) return l;
        }
        return null;
    }

    private static string HomeName(CustomerHome h) => !string.IsNullOrWhiteSpace(h.Nickname) ? h.Nickname! : $"{h.Street}, {h.City} {h.State}";

    private static CheckoutSnapshot? Read(string json)
    {
        try { return JsonSerializer.Deserialize<CheckoutSnapshot>(json, NoOptions); }
        catch (JsonException) { return null; }
    }

    private static InstallmentLineView ToLine(Installment i) => new(i.Sequence, i.Label, i.AmountMinor, i.DueDate, i.Status, i.PaidUtc, i.FailureReason);

    private static InstallmentPlanView ToView(InstallmentPlan p) => new(
        p.Id, p.OrderId, p.OrderNumber, p.TotalMinor, p.Installments.OrderBy(i => i.Sequence).Select(ToLine).ToList(),
        new AutoRenewView(p.AutoRenewOptIn, p.RenewalActive, p.ConsentUtc, p.ConsentTermsVersion, p.RevokedUtc, CheckoutValidationService.RenewalTerms, RenewalConsentTerms.Version),
        p.Installments.Where(i => i.Status == InstallmentStatus.PastDue).OrderBy(i => i.Sequence).Select(ToLine).FirstOrDefault());
}
