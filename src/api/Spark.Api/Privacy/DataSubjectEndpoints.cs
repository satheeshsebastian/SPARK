using Spark.Api.Endpoints;
using Spark.Application.Customers;
using Spark.Application.Privacy;

namespace Spark.Api.Privacy;

/// <summary>Body of POST /me/privacy/delete.</summary>
public sealed record DeleteAccountRequest(bool Confirm);

/// <summary>
/// POST /me/privacy/export, GET /me/privacy/export/{id}, POST /me/privacy/delete (contract: identity v1). Deny by default:
/// a customer session is required (401) and every operation uses the caller's own account id, so another customer's
/// data (or export job) is never reachable. Responses are <c>Cache-Control: no-store</c>; nothing is logged here.
/// </summary>
public sealed class DataSubjectEndpoints : IEndpointModule
{
    private const string AccountKey = "spark.customer.privacy.accountId";

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/me/privacy");
        group.AddEndpointFilter(Authenticate);

        group.MapPost("/export", async (HttpContext http, IDataSubjectService svc, CancellationToken ct) =>
            Results.Json(await svc.RequestExportAsync((Guid)http.Items[AccountKey]!, ct), statusCode: StatusCodes.Status202Accepted));

        group.MapGet("/export/{id:guid}", async (Guid id, HttpContext http, IDataSubjectService svc, CancellationToken ct) =>
        {
            var r = await svc.GetExportAsync((Guid)http.Items[AccountKey]!, id, ct);
            return r.Outcome == PrivacyOutcome.Ok ? Results.Ok(r.Value) : Results.Json(Error("NOT_FOUND", "Export not found."), statusCode: StatusCodes.Status404NotFound);
        });

        group.MapPost("/delete", async (DeleteAccountRequest? body, HttpContext http, IDataSubjectService svc, CancellationToken ct) =>
        {
            var r = await svc.RequestDeleteAsync((Guid)http.Items[AccountKey]!, body?.Confirm == true, ct);
            return r.Outcome switch
            {
                PrivacyOutcome.Ok => Results.Json(r.Value, statusCode: StatusCodes.Status202Accepted),
                PrivacyOutcome.Blocked => Results.Json(Error("CONFLICT", r.Message!), statusCode: StatusCodes.Status409Conflict),
                _ => Results.Json(Error("VALIDATION", r.Message!), statusCode: StatusCodes.Status400BadRequest),
            };
        });
    }

    private static async ValueTask<object?> Authenticate(EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        var http = ctx.HttpContext;
        http.Response.Headers.CacheControl = "no-store";
        var header = http.Request.Headers.Authorization.ToString();
        if (header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            var auth = http.RequestServices.GetRequiredService<ICustomerProfileService>();
            if (await auth.AuthenticateAsync(header["Bearer ".Length..].Trim(), http.RequestAborted) is { } id)
            {
                http.Items[AccountKey] = id;
                return await next(ctx);
            }
        }
        return Results.Json(Error("UNAUTHENTICATED", "Sign in to continue."), statusCode: StatusCodes.Status401Unauthorized);
    }

    private static object Error(string code, string message) => new { code, message };
}
