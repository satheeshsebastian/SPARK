using Spark.Api.Endpoints;
using Spark.Application.Customers;

namespace Spark.Api.Customers;

/// <summary>
/// GET/PUT /me/preferences (contract: identity v1). Deny by default: a customer session is required (401 otherwise) and
/// preferences are always read and written for the caller's own account. Sessions are verified through
/// <see cref="ICustomerProfileService.AuthenticateAsync"/> (US-004).
/// </summary>
public sealed class PreferenceEndpoints : IEndpointModule
{
    private const string AccountKey = "spark.customer.preferences.accountId";

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/me/preferences");
        group.AddEndpointFilter(Authenticate);

        group.MapGet("", async (HttpContext http, IPreferenceService svc, CancellationToken ct) =>
            Results.Ok(await svc.GetAsync((Guid)http.Items[AccountKey]!, ct)));

        group.MapPut("", async (PreferencesRequest? body, HttpContext http, IPreferenceService svc, CancellationToken ct) =>
        {
            if (body is null) return Results.Json(Error("VALIDATION", "Request body is required."), statusCode: StatusCodes.Status400BadRequest);
            var r = await svc.SaveAsync((Guid)http.Items[AccountKey]!, body, ct);
            return r.Outcome == CustomerOutcome.Ok
                ? Results.Ok(r.Value)
                : Results.Json(Error("VALIDATION", "Please fix the fields below.", r.Errors), statusCode: StatusCodes.Status422UnprocessableEntity);
        });
    }

    private static async ValueTask<object?> Authenticate(EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        var http = ctx.HttpContext;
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

    private static object Error(string code, string message, object? fields = null) => new { code, message, fields };
}
