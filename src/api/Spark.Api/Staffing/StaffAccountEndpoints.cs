using Spark.Api.Authorization;
using Spark.Api.Endpoints;
using Spark.Application.Authorization;
using Spark.Application.Staffing;
using Spark.Domain.Authorization;

namespace Spark.Api.Staffing;

/// <summary>
/// Location staff management and change/cancellation review (contract admin v2 and orders v2; UC-026, UC-027). Everything is under <c>/staff</c>, so the
/// US-003 guard authenticates and scopes every call (deny by default): <c>GET/POST /staff/accounts</c> and <c>POST /staff/accounts/{id}/deactivate</c>
/// (crew managers of the admin's own location only, AC-106), <c>GET /staff/change-requests</c>, <c>POST /staff/change-requests/{id}/decide</c>
/// (never refunds, AC-107/AC-108) and <c>GET /staff/orders/{id}/refund-flag</c> ("refund pending admin review", admins with refund permission only).
/// </summary>
public sealed class StaffAccountEndpoints : IEndpointModule
{
    public sealed record CreateBody(string? Name, string? Email, string? Role, Guid? LocationId);

    public sealed record DecideBody(string? Decision, string? Reason);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapGet("/staff/accounts", async (Guid? locationId, HttpContext http, IStaffAccountService svc, CancellationToken ct) =>
        {
            var r = await svc.ListAsync(Principal(http), locationId, ct);
            return r.Outcome == StaffOutcome.Ok ? Results.Ok(new { scope = r.Value!.Scope.Select(ToLocation), items = r.Value.Items.Select(ToAccount) }) : Failure(r);
        }).RequireStaffPermission(StaffPermission.ManageCrewManagers);

        app.MapPost("/staff/accounts", async (CreateBody? body, HttpContext http, IStaffAccountService svc, CancellationToken ct) =>
        {
            var r = await svc.CreateAsync(Principal(http), body is null ? null : new CreateStaffInput(body.Name, body.Email, body.Role, body.LocationId), ct);
            return r.Outcome == StaffOutcome.Ok
                ? Results.Json(new { account = ToAccount(r.Value!.Account), temporaryPassword = r.Value.TemporaryPassword, audited = true }, statusCode: StatusCodes.Status201Created)
                : Failure(r);
        }).RequireStaffPermission(StaffPermission.ManageCrewManagers);

        app.MapPost("/staff/accounts/{id:guid}/deactivate", async (Guid id, HttpContext http, IStaffAccountService svc, CancellationToken ct) =>
        {
            var r = await svc.DeactivateAsync(Principal(http), id, ct);
            return r.Outcome == StaffOutcome.Ok ? Results.Ok(new { account = ToAccount(r.Value!), audited = true }) : Failure(r);
        }).RequireStaffPermission(StaffPermission.ManageCrewManagers);

        app.MapGet("/staff/change-requests", async (string? status, Guid? locationId, HttpContext http, IStaffAccountService svc, CancellationToken ct) =>
        {
            var r = await svc.ListRequestsAsync(Principal(http), status, locationId, ct);
            return r.Outcome == StaffOutcome.Ok ? Results.Ok(new { scope = r.Value!.Scope.Select(ToLocation), items = r.Value.Items.Select(ToItem) }) : Failure(r);
        }).RequireStaffPermission(StaffPermission.ApproveChangeRequests);

        app.MapPost("/staff/change-requests/{id:guid}/decide", async (Guid id, DecideBody? body, HttpContext http, IStaffAccountService svc, CancellationToken ct) =>
        {
            var r = await svc.DecideAsync(Principal(http), id, body is null ? null : new DecideInput(body.Decision, body.Reason), ct);
            if (r.Outcome != StaffOutcome.Ok) return Failure(r);
            var v = r.Value!;
            return Results.Ok(new { request = ToItem(v.Request), auditEntryId = v.AuditEntryId, customerEmailed = v.CustomerEmailed, refundCreated = v.RefundCreated });
        }).RequireStaffPermission(StaffPermission.ApproveChangeRequests);

        app.MapGet("/staff/orders/{id:guid}/refund-flag", async (Guid id, HttpContext http, IStaffAccountService svc, CancellationToken ct) =>
        {
            var r = await svc.GetRefundFlagAsync(Principal(http), id, ct);
            return r.Outcome == StaffOutcome.Ok ? Results.Ok(new { refundPending = r.Value!.RefundPending, requestNumber = r.Value.RequestNumber, label = r.Value.RefundPending ? "Refund pending admin review" : null }) : Failure(r);
        }).RequireStaffPermission(StaffPermission.IssueRefunds);
    }

    private static StaffPrincipal Principal(HttpContext http) => (StaffPrincipal)http.Items[StaffAuthorizationExtensions.PrincipalItemKey]!;

    private static IResult Failure<T>(StaffResult<T> r) => r.Outcome switch
    {
        StaffOutcome.Forbidden => Results.Json(new { code = "FORBIDDEN", message = "You do not have permission to do this." }, statusCode: StatusCodes.Status403Forbidden),
        StaffOutcome.NotFound => Results.Json(new { code = "NOT_FOUND", message = r.Message ?? "We could not find that." }, statusCode: StatusCodes.Status404NotFound),
        StaffOutcome.Conflict => Results.Json(new { code = "ALREADY_DECIDED", message = r.Message }, statusCode: StatusCodes.Status409Conflict),
        _ => Results.Json(new { code = "VALIDATION_FAILED", message = "Check the highlighted fields.", errors = r.Errors }, statusCode: StatusCodes.Status400BadRequest),
    };

    private static object ToLocation(LocationRef l) => new { id = l.Id, name = l.Name };

    private static object ToAccount(StaffAccountView a) => new
    {
        id = a.Id, name = a.Name, email = a.Email, role = a.Role, roleLabel = a.RoleLabel, active = a.Active,
        locations = a.Locations.Select(ToLocation), canDeactivate = a.CanDeactivate,
    };

    private static object ToItem(ChangeReviewItem i) => new
    {
        id = i.Id, number = i.Number, orderId = i.OrderId, orderNumber = i.OrderNumber, customerName = i.CustomerName, type = i.Type, status = i.Status,
        reason = i.Reason, requestedDate = i.RequestedDate, createdUtc = i.CreatedUtc, locationId = i.LocationId, locationName = i.LocationName,
        decisionReason = i.DecisionReason, decidedUtc = i.DecidedUtc, refundPending = i.RefundPending,
    };
}
