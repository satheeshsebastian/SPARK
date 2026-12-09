using Spark.Api.Authorization;
using Spark.Api.Endpoints;
using Spark.Application.AdminPricing;
using Spark.Application.Authorization;
using Spark.Domain.Audit;
using Spark.Domain.Authorization;

namespace Spark.Api.AdminPricing;

/// <summary>
/// Admin pricing configuration and audit log (contract admin v2, UC-018): <c>GET/PUT /admin/pricing/config</c> and <c>GET /admin/audit</c>.
/// Central Admin only (ChangePrices), deny by default. A PUT saves the next effective-dated version; confirmed orders are unaffected (AC-088).
/// </summary>
public sealed class PricingConfigEndpoints : IEndpointModule
{
    public sealed record AddOnPriceBody(Guid? AddOnId, long? Price);

    public sealed record FeeBody(string? Code, long? Amount);

    public sealed record EligibilityBody(Guid? RuleId, bool? Eligible);

    public sealed record LoyaltyRateBody(string? TierCode, decimal? EarnRate);

    public sealed record ConfigBody(
        DateOnly? EffectiveFrom, string? GiftTerms, List<AddOnPriceBody>? AddOnPrices, List<FeeBody>? Fees, decimal? DiscountCapPct,
        List<EligibilityBody>? DiscountEligibility, List<LoyaltyRateBody>? LoyaltyRates);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/admin");
        admin.AddEndpointFilter(AdminGuard);

        admin.MapGet("/pricing/config", async (DateOnly? asOf, IPricingConfigService svc, CancellationToken ct) =>
        {
            var view = await svc.GetAsync(asOf, ct);
            return Results.Ok(new
            {
                active = ToDto(view.Active),
                versions = view.Versions.Select(v => new { version = v.Version, effectiveFrom = v.EffectiveFrom, createdUtc = v.CreatedUtc, createdByStaffId = v.CreatedByStaffId }),
            });
        });

        admin.MapPut("/pricing/config", async (ConfigBody? body, HttpContext http, IPricingConfigService svc, CancellationToken ct) =>
        {
            var r = await svc.SaveAsync(Actor(http), ToInput(body), ct);
            return r.Outcome switch
            {
                PricingConfigOutcome.Ok => Results.Ok(new { config = ToDto(r.Config!), auditEntryId = r.AuditEntryId }),
                PricingConfigOutcome.RateOrder => Results.Json(new { code = "TIER_RATE_ORDER", message = r.Errors!["loyaltyRates"], errors = r.Errors }, statusCode: StatusCodes.Status422UnprocessableEntity),
                _ => Results.Json(new { code = "VALIDATION_FAILED", message = "Check the highlighted fields.", errors = r.Errors }, statusCode: StatusCodes.Status400BadRequest),
            };
        });

        admin.MapGet("/audit", async (string? actor, string? area, DateOnly? from, DateOnly? to, IAuditLog audit, CancellationToken ct) =>
        {
            if (!string.IsNullOrWhiteSpace(area) && !AuditEntry.Areas.Contains(area.Trim().ToUpperInvariant()))
                return Results.Json(new { code = "VALIDATION_FAILED", message = "Check the filters.", errors = new { area = "Choose PRICING, PACKAGE, PROMOTION or REFUND." } }, statusCode: StatusCodes.Status400BadRequest);
            var entries = await audit.ListAsync(new AuditFilter(actor, area?.Trim().ToUpperInvariant(), from, to), ct);
            return Results.Ok(new
            {
                entries = entries.Select(e => new { id = e.Id, at = e.OccurredUtc, actorId = e.ActorId, actor = e.ActorName, area = e.Area, action = e.Action, before = e.Before, after = e.After }),
            });
        });
    }

    private static Guid Actor(HttpContext http) => ((StaffPrincipal)http.Items[StaffAuthorizationExtensions.PrincipalItemKey]!).StaffId;

    private static PricingConfigInput ToInput(ConfigBody? b) => new(
        b?.EffectiveFrom,
        b?.GiftTerms,
        ToMap(b?.AddOnPrices, p => p.AddOnId ?? Guid.Empty, p => p.Price ?? 0),
        ToMap(b?.Fees, f => (f.Code ?? "").Trim().ToUpperInvariant(), f => f.Amount ?? -1),
        b?.DiscountCapPct,
        ToMap(b?.DiscountEligibility?.Where(e => e?.RuleId is not null).ToList(), e => e.RuleId!.Value, e => e.Eligible ?? false),
        ToMap(b?.LoyaltyRates, r => (r.TierCode ?? "").Trim().ToUpperInvariant(), r => r.EarnRate ?? -1));

    /// <summary>Builds a map from a list section; a later duplicate key wins instead of throwing. Null stays null (section not sent).</summary>
    private static Dictionary<TKey, TValue>? ToMap<TItem, TKey, TValue>(List<TItem>? items, Func<TItem, TKey> key, Func<TItem, TValue> value) where TKey : notnull
    {
        if (items is null) return null;
        var map = new Dictionary<TKey, TValue>();
        foreach (var item in items.Where(i => i is not null)) map[key(item)] = value(item);
        return map;
    }

    private static object ToDto(PricingConfigSnapshot c) => new
    {
        version = c.Version,
        effectiveFrom = c.EffectiveFrom,
        giftTerms = c.GiftTerms,
        discountCapPct = c.DiscountCapPct,
        addOnPrices = c.AddOnPrices.Select(p => new { addOnId = p.Key, price = p.Value }),
        fees = c.Fees.Select(f => new { code = f.Key, amount = f.Value }),
        discountEligibility = c.DiscountEligibility.Select(e => new { ruleId = e.Key, eligible = e.Value }),
        loyaltyRates = c.LoyaltyRates.Select(r => new { tierCode = r.Key, earnRate = r.Value }),
        createdUtc = c.CreatedUtc,
    };

    /// <summary>Same US-003 staff authentication as the other admin routes, requiring the change prices permission.</summary>
    private static async ValueTask<object?> AdminGuard(EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        var http = ctx.HttpContext;
        var svc = http.RequestServices.GetRequiredService<IStaffRoleService>();
        var log = http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Spark.StaffAuthorization");

        var header = http.Request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            return Results.Json(new { code = "UNAUTHENTICATED", message = "Sign in to continue." }, statusCode: StatusCodes.Status401Unauthorized);

        var auth = await svc.AuthenticateAsync(header["Bearer ".Length..].Trim(), http.RequestAborted);
        if (auth.Outcome == StaffAuthOutcome.Expired)
            return Results.Json(new { code = "UNAUTHENTICATED", message = "Your session has expired. Sign in again." }, statusCode: StatusCodes.Status401Unauthorized);
        if (auth.Outcome != StaffAuthOutcome.Authenticated || auth.Principal is null
            || svc.Authorize(auth.Principal, [StaffPermission.StaffAccess, StaffPermission.ChangePrices], null) != AccessDecision.Allowed)
        {
            log.LogWarning("Admin pricing denied. Method={Method} Path={Path} StaffId={StaffId}",
                http.Request.Method, http.Request.Path.Value, auth.Principal?.StaffId);
            return Results.Json(new { code = "FORBIDDEN", message = "You do not have permission to do this." }, statusCode: StatusCodes.Status403Forbidden);
        }
        http.Items[StaffAuthorizationExtensions.PrincipalItemKey] = auth.Principal;
        return await next(ctx);
    }
}
