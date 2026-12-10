using Spark.Api.Authorization;
using Spark.Api.Endpoints;
using Spark.Application.Authorization;
using Spark.Application.Customers;
using Spark.Application.Payments;
using Spark.Domain.Authorization;

namespace Spark.Api.Payments;

/// <summary>
/// Pay in full or in installments, auto-renew consent and failed-installment handling (contract cart-checkout v2, UC-028).
/// Customer (session required): <c>GET /checkout/payment-options?validationId</c> (both options with their complete schedule, AC-109/AC-110),
/// <c>GET /me/installments</c> and <c>PUT /me/installments/{id}/auto-renew {optIn, termsVersion}</c> (consent or revoke, AC-111).
/// Staff (US-003 guard): <c>GET /staff/installments/past-due</c> (scoped to the staff member's locations, AC-112) and, for Central Admin,
/// <c>POST /staff/installments/run-due</c>, which runs the scheduled charge job once.
/// </summary>
public sealed class InstallmentPlanEndpoints : IEndpointModule
{
    public sealed record AutoRenewBody(bool? OptIn, string? TermsVersion);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapGet("/checkout/payment-options", async (Guid? validationId, HttpContext http, ICustomerProfileService profiles, IInstallmentPlanService svc, CancellationToken ct) =>
        {
            if (await Authenticate(http, profiles, ct) is not { } account) return Unauthenticated();
            var r = await svc.GetOptionsAsync(account, validationId, ct);
            return r.Outcome == InstallmentOutcome.Ok ? Results.Ok(ToDto(r.Value!)) : Failure(r);
        });

        app.MapGet("/me/installments", async (HttpContext http, ICustomerProfileService profiles, IInstallmentPlanService svc, CancellationToken ct) =>
        {
            if (await Authenticate(http, profiles, ct) is not { } account) return Unauthenticated();
            return Results.Ok(new { items = (await svc.ListAsync(account, ct)).Select(ToDto) });
        });

        app.MapPut("/me/installments/{id:guid}/auto-renew", async (Guid id, AutoRenewBody? body, HttpContext http, ICustomerProfileService profiles, IInstallmentPlanService svc, CancellationToken ct) =>
        {
            if (await Authenticate(http, profiles, ct) is not { } account) return Unauthenticated();
            var r = await svc.SetAutoRenewAsync(account, id, body?.OptIn, body?.TermsVersion, ct);
            return r.Outcome == InstallmentOutcome.Ok ? Results.Ok(ToDto(r.Value!)) : Failure(r);
        });

        app.MapGet("/staff/installments/past-due", async (Guid? locationId, HttpContext http, IInstallmentPlanService svc, CancellationToken ct) =>
        {
            var r = await svc.ListPastDueAsync(Principal(http), locationId, ct);
            if (r.Outcome != InstallmentOutcome.Ok) return Failure(r);
            return Results.Ok(new
            {
                scope = r.Value!.Scope, locationScoped = r.Value.LocationScoped,
                items = r.Value.Items.Select(i => new
                {
                    id = i.Id, orderNumber = i.OrderNumber, customer = i.CustomerName, sequence = i.Sequence, installmentCount = i.InstallmentCount,
                    amount = Money(i.AmountMinor), daysLate = i.DaysLate, customerEmailed = i.CustomerEmailed, locationName = i.LocationName,
                }),
            });
        }).RequireStaffPermission(StaffPermission.ViewBookings);

        app.MapPost("/staff/installments/run-due", async (IInstallmentPlanService svc, CancellationToken ct) =>
        {
            var r = await svc.RunDueChargesAsync(ct);
            return Results.Ok(new { charged = r.Charged, pastDue = r.PastDue });
        }).RequireStaffPermission(StaffPermission.ViewAllLocations);
    }

    private static StaffPrincipal Principal(HttpContext http) => (StaffPrincipal)http.Items[StaffAuthorizationExtensions.PrincipalItemKey]!;

    private static async Task<Guid?> Authenticate(HttpContext http, ICustomerProfileService profiles, CancellationToken ct)
    {
        var header = http.Request.Headers.Authorization.ToString();
        return header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? await profiles.AuthenticateAsync(header["Bearer ".Length..].Trim(), ct)
            : null;
    }

    private static IResult Unauthenticated() =>
        Results.Json(new { code = "UNAUTHENTICATED", message = "Sign in to continue." }, statusCode: StatusCodes.Status401Unauthorized);

    private static object Money(long minor) => new { amount = minor / 100m, minor, currency = "USD" };

    private static IResult Failure<T>(InstallmentResult<T> r) => r.Outcome switch
    {
        InstallmentOutcome.Invalid => Results.Json(
            new { code = r.Code ?? "VALIDATION_FAILED", message = r.Message ?? "Check the highlighted fields.", errors = r.Errors }, statusCode: StatusCodes.Status400BadRequest),
        InstallmentOutcome.NotFound => Results.Json(new { code = r.Code ?? "NOT_FOUND", message = r.Message ?? "We could not find that." }, statusCode: StatusCodes.Status404NotFound),
        InstallmentOutcome.Forbidden => Results.Json(new { code = "FORBIDDEN", message = "You do not have permission to do this." }, statusCode: StatusCodes.Status403Forbidden),
        _ => Results.Json(new { code = r.Code ?? "CONFLICT", message = r.Message }, statusCode: StatusCodes.Status409Conflict),
    };

    private static object ToDto(ScheduleLine l) => new { sequence = l.Sequence, label = l.Label, season = l.Season, year = l.Year, amount = Money(l.AmountMinor), dueDate = l.DueDate };

    private static object? ToDto(PayOptionView? o) => o is null ? null : new { mode = o.Mode, dueNow = Money(o.DueNowMinor), schedule = o.Schedule.Select(ToDto) };

    private static object ToDto(PaymentOptionsView v) => new
    {
        validationId = v.ValidationId, total = Money(v.TotalMinor), installmentsEligible = v.InstallmentsEligible, full = ToDto(v.Full), installments = ToDto(v.Installments),
        renewalTerms = v.RenewalTerms, termsVersion = v.TermsVersion,
    };

    private static object ToDto(InstallmentLineView i) => new
    {
        sequence = i.Sequence, label = i.Label, amount = Money(i.AmountMinor), dueDate = i.DueDate, status = i.Status, paidUtc = i.PaidUtc, failureReason = i.FailureReason,
    };

    private static object ToDto(InstallmentPlanView p) => new
    {
        id = p.Id, orderId = p.OrderId, orderNumber = p.OrderNumber, total = Money(p.TotalMinor), installments = p.Installments.Select(ToDto),
        autoRenew = new
        {
            optedIn = p.AutoRenew.OptedIn, active = p.AutoRenew.Active, consentUtc = p.AutoRenew.ConsentUtc, termsVersion = p.AutoRenew.TermsVersion,
            revokedUtc = p.AutoRenew.RevokedUtc, terms = p.AutoRenew.Terms, currentTermsVersion = p.AutoRenew.CurrentTermsVersion,
        },
        pastDue = p.PastDue is null ? null : ToDto(p.PastDue),
    };
}
