using Spark.Api.Authorization;
using Spark.Api.Endpoints;
using Spark.Application.Authorization;
using Spark.Application.Customers;
using Spark.Application.Pricing;
using Spark.Domain.Authorization;
using Spark.Domain.Pricing;

namespace Spark.Api.Pricing;

/// <summary>
/// Discounts (contract pricing v2, UC-008). Customer: <c>POST /pricing/summary</c> prices a stored quote (<c>quoteId</c>) or lines
/// and returns the quote with every applied discount by name, the cap and <c>capApplied</c>; the frozen quote endpoint is composed, not changed.
/// Staff (Central Admin, ChangeDiscountLoyaltyRules; deny by default): <c>/admin/discount-rules</c> and <c>/admin/discount-cap</c>.
/// </summary>
public sealed class DiscountRuleEndpoints : IEndpointModule
{
    public sealed record SummaryBody(string? QuoteId, List<QuoteCalculatorEndpoints.LineBody>? Lines, Guid? PlanId);

    public sealed record RuleBody(string? Name, string? Type, decimal? Value, int? MinCount, DateOnly? ValidFrom, DateOnly? ValidTo, int? Priority, bool? Active);

    public sealed record CapBody(decimal? MaxDiscountPct);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapPost("/pricing/summary", async (SummaryBody? body, HttpContext http, ICustomerProfileService profiles, IDiscountRuleService svc, CancellationToken ct) =>
        {
            if (await Account(http, profiles, ct) is not { } account) return Json("UNAUTHENTICATED", "Sign in to continue.", StatusCodes.Status401Unauthorized);
            var quote = body?.Lines is null ? null : new QuoteRequest(body.Lines.Select(l => new QuoteLineRequest(
                l?.PackageId, l?.Scope, l?.TierId, l?.Rooms, l?.RoomTypes, l?.Areas, l?.AddOns?.Select(a => new QuoteAddOnRequest(a?.AddOnId, a?.Qty)).ToList())).ToList());
            var r = await svc.SummarizeAsync(account, body is null ? null : new PricingSummaryRequest(body.QuoteId, quote, body.PlanId), ct);
            return r.Outcome switch
            {
                SummaryOutcome.Ok => Results.Ok(ToDto(r)),
                SummaryOutcome.NotFound => Json("NOT_FOUND", "We could not find that quote.", StatusCodes.Status404NotFound),
                SummaryOutcome.Invalid => Results.Json(new { code = "VALIDATION_FAILED", message = "Check the highlighted fields.", errors = r.Errors }, statusCode: StatusCodes.Status400BadRequest),
                _ => Json(r.Code ?? "REJECTED", r.Message ?? "We could not price that selection.", StatusCodes.Status422UnprocessableEntity),
            };
        });

        var rules = app.MapGroup("/admin/discount-rules");
        rules.AddEndpointFilter(AdminGuard);
        rules.MapGet("", async (IDiscountRuleService svc, CancellationToken ct) =>
            Results.Ok(new { rules = (await svc.ListAsync(ct)).Select(ToDto) }));
        rules.MapPost("", async (RuleBody? b, IDiscountRuleService svc, CancellationToken ct) =>
            RuleResult(await svc.CreateAsync(ToInput(b), ct), true));
        rules.MapPut("/{id:guid}", async (Guid id, RuleBody? b, IDiscountRuleService svc, CancellationToken ct) =>
            RuleResult(await svc.UpdateAsync(id, ToInput(b), ct), false));

        var cap = app.MapGroup("/admin/discount-cap");
        cap.AddEndpointFilter(AdminGuard);
        cap.MapGet("", async (IDiscountRuleService svc, CancellationToken ct) => Results.Ok(new { maxDiscountPct = await svc.GetCapAsync(ct) }));
        cap.MapPut("", async (CapBody? b, IDiscountRuleService svc, CancellationToken ct) =>
        {
            var r = await svc.SetCapAsync(b?.MaxDiscountPct, ct);
            return r.Outcome == DiscountOutcomeKind.Ok
                ? Results.Ok(new { maxDiscountPct = r.MaxDiscountPct })
                : Results.Json(new { code = "VALIDATION_FAILED", message = "Check the highlighted fields.", errors = r.Errors }, statusCode: StatusCodes.Status400BadRequest);
        });
    }

    private static async Task<Guid?> Account(HttpContext http, ICustomerProfileService profiles, CancellationToken ct)
    {
        var header = http.Request.Headers.Authorization.ToString();
        return header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? await profiles.AuthenticateAsync(header["Bearer ".Length..].Trim(), ct)
            : null;
    }

    private static IResult Json(string code, string message, int status) => Results.Json(new { code, message }, statusCode: status);

    private static DiscountRuleInput ToInput(RuleBody? b) => new(b?.Name, b?.Type, b?.Value, b?.MinCount, b?.ValidFrom, b?.ValidTo, b?.Priority, b?.Active);

    private static IResult RuleResult(DiscountRuleResult r, bool created) => r.Outcome switch
    {
        DiscountOutcomeKind.Ok => created ? Results.Json(ToDto(r.Rule!), statusCode: StatusCodes.Status201Created) : Results.Ok(ToDto(r.Rule!)),
        DiscountOutcomeKind.NotFound => Json("NOT_FOUND", "Not found.", StatusCodes.Status404NotFound),
        _ => Results.Json(new { code = "VALIDATION_FAILED", message = "Check the highlighted fields.", errors = r.Errors }, statusCode: StatusCodes.Status400BadRequest),
    };

    private static object ToDto(DiscountRule r) => new
    {
        id = r.Id, name = r.Name, type = DiscountRule.TypeCode(r.Type), value = r.Value, eligibility = new { minCount = r.MinCount },
        validFrom = r.ValidFrom, validTo = r.ValidTo, priority = r.Priority, active = r.Active, version = r.Version,
    };

    private static object Money(long minor) => new { amount = minor / 100m, minor, currency = PackageQuote.UsdCurrency };

    private static object ToDto(PricingSummaryResult r)
    {
        var q = r.Quote!;
        var d = r.Discounts!;
        return new
        {
            quoteId = q.Id,
            currency = q.Currency,
            configVersion = q.ConfigVersion,
            expiresAt = q.ExpiresUtc,
            lines = r.Lines!.Select(l => new
            {
                lineId = l.LineId,
                packageId = l.PackageId,
                package = l.Package,
                tierId = l.TierId,
                tier = l.Tier,
                parts = PartsOf(l),
                addOns = l.AddOns.Select(a => new { addOnId = a.AddOnId, name = a.Name, qty = a.Qty, unitPrice = Money(a.UnitPrice), total = Money(a.Total) }),
                subtotal = Money(l.Subtotal),
            }),
            subtotal = Money(d.Subtotal),
            discounts = d.Discounts.Select(x => new { ruleId = x.RuleId, name = x.Name, type = x.Type, percent = x.Percent, savings = Money(x.Savings), appliedTo = x.AppliedTo }),
            discountTotal = Money(d.TotalDiscount),
            cap = new { maxDiscountPct = d.CapPct, amount = Money(d.CapMinor) },
            capApplied = d.CapApplied,
            taxes = Array.Empty<object>(),
            totalDue = Money(d.TotalDue),
        };
    }

    private static List<object> PartsOf(QuoteLine l)
    {
        var parts = new List<object>();
        if (l.Interior is { } i)
            parts.Add(new
            {
                kind = "INTERIOR", @base = Money(i.Base), rooms = i.Rooms, includedRooms = i.IncludedRooms, extraRooms = i.ExtraRooms,
                extraRoomPrice = Money(i.ExtraRoomPrice), extraRoomsTotal = Money(i.ExtraRoomsTotal), total = Money(i.Total),
            });
        if (l.Exterior is { } e)
            parts.Add(new
            {
                kind = "EXTERIOR", @base = Money(e.Base),
                optionalAreas = e.OptionalAreas.Select(a => new { areaId = a.AreaId, name = a.Name, price = Money(a.Price) }),
                total = Money(e.Total),
            });
        return parts;
    }

    /// <summary>Same US-003 staff authentication as the other admin routes, requiring the discount and loyalty rules permission.</summary>
    private static async ValueTask<object?> AdminGuard(EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        var http = ctx.HttpContext;
        var svc = http.RequestServices.GetRequiredService<IStaffRoleService>();
        var log = http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Spark.StaffAuthorization");

        var header = http.Request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            return Json("UNAUTHENTICATED", "Sign in to continue.", StatusCodes.Status401Unauthorized);

        var auth = await svc.AuthenticateAsync(header["Bearer ".Length..].Trim(), http.RequestAborted);
        if (auth.Outcome == StaffAuthOutcome.Expired)
            return Json("UNAUTHENTICATED", "Your session has expired. Sign in again.", StatusCodes.Status401Unauthorized);
        if (auth.Outcome != StaffAuthOutcome.Authenticated || auth.Principal is null
            || svc.Authorize(auth.Principal, [StaffPermission.StaffAccess, StaffPermission.ChangeDiscountLoyaltyRules], null) != AccessDecision.Allowed)
        {
            log.LogWarning("Discount configuration denied. Method={Method} Path={Path} StaffId={StaffId}",
                http.Request.Method, http.Request.Path.Value, auth.Principal?.StaffId);
            return Json("FORBIDDEN", "You do not have permission to do this.", StatusCodes.Status403Forbidden);
        }
        http.Items[StaffAuthorizationExtensions.PrincipalItemKey] = auth.Principal;
        return await next(ctx);
    }
}
