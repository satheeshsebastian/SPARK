using Spark.Api.Authorization;
using Spark.Api.Endpoints;
using Spark.Application.Authorization;
using Spark.Application.Customers;
using Spark.Application.Loyalty;
using Spark.Domain.Authorization;
using Spark.Domain.Loyalty;

namespace Spark.Api.Loyalty;

/// <summary>
/// Loyalty ledger (contract pricing v2, UC-009). Customer (signed in via the customer session): <c>GET /me/loyalty</c> balance, rates and dated activity,
/// <c>GET /me/loyalty/rewards</c>, <c>GET /me/loyalty/orders/{orderRef}</c> points on an order, <c>POST /me/loyalty/redeem</c> (idempotent per order).
/// Staff (Central Admin, ChangeDiscountLoyaltyRules; deny by default): <c>/admin/loyalty/rates</c> (422 TIER_RATE_ORDER), <c>POST /admin/loyalty/earn</c> at
/// service completion and <c>POST /admin/loyalty/refund</c>. Checkout composes these; the frozen quote and summary endpoints are untouched.
/// </summary>
public sealed class LoyaltyLedgerEndpoints : IEndpointModule
{
    public sealed record RedeemBody(string? OrderRef, string? RewardId, long? PayableMinor);

    public sealed record EarnBody(Guid? AccountId, string? OrderRef, string? LineRef, string? TierCode, long? EligibleMinor, DateTimeOffset? CompletedAt, string? Description);

    public sealed record RefundBody(Guid? AccountId, string? OrderRef);

    public sealed record RateBody(string? TierCode, decimal? EarnRate, DateTimeOffset? EffectiveFrom);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var me = app.MapGroup("/me/loyalty");
        me.MapGet("", async (HttpContext http, ICustomerProfileService profiles, ILoyaltyLedgerService svc, CancellationToken ct) =>
        {
            if (await Account(http, profiles, ct) is not { } account) return Unauthenticated();
            var s = await svc.GetSummaryAsync(account, ct);
            return Results.Ok(new
            {
                balance = s.Balance,
                rates = s.Rates.Select(r => new { tierCode = r.TierCode, earnRate = r.EarnRate }),
                activity = s.Activity.Select(ToDto),
            });
        });
        me.MapGet("/rewards", async (HttpContext http, ICustomerProfileService profiles, ILoyaltyLedgerService svc, CancellationToken ct) =>
        {
            if (await Account(http, profiles, ct) is null) return Unauthenticated();
            return Results.Ok(new { rewards = svc.Rewards().Select(r => new { id = r.Id, name = r.Name, points = r.Points, value = Money(r.ValueMinor) }) });
        });
        me.MapGet("/orders/{orderRef}", async (string orderRef, HttpContext http, ICustomerProfileService profiles, ILoyaltyLedgerService svc, CancellationToken ct) =>
        {
            if (await Account(http, profiles, ct) is not { } account) return Unauthenticated();
            return await svc.GetOrderAsync(account, orderRef, ct) is { } o
                ? Results.Ok(new { orderRef = o.OrderRef, pointsEarned = o.Earned, pointsRedeemed = o.Redeemed, redeemedValue = Money(o.RedeemedValueMinor), pointsReversed = o.Reversed, pointsRestored = o.Restored })
                : Json("NOT_FOUND", "There is no loyalty activity for that order.", StatusCodes.Status404NotFound);
        });
        me.MapPost("/redeem", async (RedeemBody? b, HttpContext http, ICustomerProfileService profiles, ILoyaltyLedgerService svc, CancellationToken ct) =>
        {
            if (await Account(http, profiles, ct) is not { } account) return Unauthenticated();
            var r = await svc.RedeemAsync(account, b?.OrderRef, b?.RewardId, b?.PayableMinor, ct);
            return r.Outcome switch
            {
                LoyaltyOutcome.Ok => Results.Ok(new
                {
                    orderRef = r.Entry!.OrderRef, pointsRedeemed = -r.Entry.Points, discount = Money(r.Entry.ValueMinor ?? 0),
                    payableAfter = r.PayableAfterMinor is { } p ? Money(p) : null, balance = r.Balance, alreadyRedeemed = r.Duplicate,
                }),
                LoyaltyOutcome.InsufficientPoints => Json("INSUFFICIENT_POINTS", "You do not have enough points for that reward.", StatusCodes.Status422UnprocessableEntity),
                LoyaltyOutcome.Conflict => Json("REDEMPTION_CONFLICT", "This order already has a different redemption or was refunded.", StatusCodes.Status409Conflict),
                _ => Invalid(r.Errors),
            };
        });

        var admin = app.MapGroup("/admin/loyalty");
        admin.AddEndpointFilter(AdminGuard);
        admin.MapGet("/rates", async (ILoyaltyLedgerService svc, CancellationToken ct) =>
            Results.Ok(new { rates = (await svc.GetRatesAsync(null, ct)).Select(r => new { tierCode = r.TierCode, earnRate = r.EarnRate }) }));
        admin.MapPut("/rates", async (RateBody? b, ILoyaltyLedgerService svc, CancellationToken ct) =>
        {
            var r = await svc.SetRateAsync(b?.TierCode, b?.EarnRate, b?.EffectiveFrom, ct);
            return r.Outcome switch
            {
                LoyaltyOutcome.Ok => Results.Ok(new { rates = (await svc.GetRatesAsync(null, ct)).Select(x => new { tierCode = x.TierCode, earnRate = x.EarnRate }) }),
                LoyaltyOutcome.RateOrder => Json("TIER_RATE_ORDER", r.Errors!["earnRate"], StatusCodes.Status422UnprocessableEntity),
                _ => Invalid(r.Errors),
            };
        });
        admin.MapPost("/earn", async (EarnBody? b, ILoyaltyLedgerService svc, CancellationToken ct) =>
        {
            var r = await svc.EarnAsync(b?.AccountId ?? Guid.Empty, b is null ? null : new EarnRequest(b.OrderRef, b.LineRef, b.TierCode, b.EligibleMinor, b.CompletedAt, b.Description), ct);
            if (r.Outcome != LoyaltyOutcome.Ok) return Invalid(r.Errors);
            var body = new { entry = ToDto(r.Entry!), pointsEarned = r.Entry!.Points, balance = r.Balance, alreadyCredited = r.Duplicate };
            return r.Duplicate ? Results.Ok(body) : Results.Json(body, statusCode: StatusCodes.Status201Created);
        });
        admin.MapPost("/refund", async (RefundBody? b, ILoyaltyLedgerService svc, CancellationToken ct) =>
        {
            var r = await svc.RefundAsync(b?.AccountId ?? Guid.Empty, b?.OrderRef, ct);
            return r.Outcome switch
            {
                LoyaltyOutcome.Ok => Results.Ok(new { pointsReversed = r.ReversedPoints, pointsRestored = r.RestoredPoints, balance = r.Balance, alreadyRefunded = r.Duplicate }),
                LoyaltyOutcome.NotFound => Json("NOT_FOUND", "There is no loyalty activity for that order.", StatusCodes.Status404NotFound),
                _ => Invalid(new Dictionary<string, string> { ["orderRef"] = "Enter the order reference." }),
            };
        });
    }

    private static async Task<Guid?> Account(HttpContext http, ICustomerProfileService profiles, CancellationToken ct)
    {
        var header = http.Request.Headers.Authorization.ToString();
        return header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? await profiles.AuthenticateAsync(header["Bearer ".Length..].Trim(), ct)
            : null;
    }

    private static IResult Unauthenticated() => Json("UNAUTHENTICATED", "Sign in to continue.", StatusCodes.Status401Unauthorized);

    private static IResult Json(string code, string message, int status) => Results.Json(new { code, message }, statusCode: status);

    private static IResult Invalid(IReadOnlyDictionary<string, string>? errors) =>
        Results.Json(new { code = "VALIDATION_FAILED", message = "Check the highlighted fields.", errors }, statusCode: StatusCodes.Status400BadRequest);

    private static object Money(long minor) => new { amount = minor / 100m, minor, currency = "USD" };

    private static object ToDto(LoyaltyEntry e) => new
    {
        id = e.Id, kind = e.Kind.ToString().ToUpperInvariant(), points = e.Points, orderRef = e.OrderRef, description = e.Description, at = e.At,
    };

    /// <summary>Same US-003 staff authentication as the other admin routes, requiring the discount and loyalty rules permission.</summary>
    private static async ValueTask<object?> AdminGuard(EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        var http = ctx.HttpContext;
        var svc = http.RequestServices.GetRequiredService<IStaffRoleService>();
        var log = http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Spark.StaffAuthorization");

        var header = http.Request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return Unauthenticated();

        var auth = await svc.AuthenticateAsync(header["Bearer ".Length..].Trim(), http.RequestAborted);
        if (auth.Outcome == StaffAuthOutcome.Expired)
            return Json("UNAUTHENTICATED", "Your session has expired. Sign in again.", StatusCodes.Status401Unauthorized);
        if (auth.Outcome != StaffAuthOutcome.Authenticated || auth.Principal is null
            || svc.Authorize(auth.Principal, [StaffPermission.StaffAccess, StaffPermission.ChangeDiscountLoyaltyRules], null) != AccessDecision.Allowed)
        {
            log.LogWarning("Loyalty administration denied. Method={Method} Path={Path} StaffId={StaffId}",
                http.Request.Method, http.Request.Path.Value, auth.Principal?.StaffId);
            return Json("FORBIDDEN", "You do not have permission to do this.", StatusCodes.Status403Forbidden);
        }
        http.Items[StaffAuthorizationExtensions.PrincipalItemKey] = auth.Principal;
        return await next(ctx);
    }
}
