using Spark.Api.Endpoints;
using Spark.Application.Customers;

namespace Spark.Api.Customers;

/// <summary>
/// GET/PUT /me/profile and GET/POST/PUT/DELETE /me/homes[/{id}] (contract: identity v1). Deny by default: every route needs a customer
/// session (401 otherwise) and every home lookup is scoped to the caller's account, so another customer's id is a 404.
/// Customer sessions are verified through <see cref="ICustomerProfileService.AuthenticateAsync"/>; see the story report for the interim credential.
/// </summary>
public sealed class CustomerProfileEndpoints : IEndpointModule
{
    private const string AccountKey = "spark.customer.accountId";

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var me = app.MapGroup("/me");
        me.AddEndpointFilter(Authenticate);

        me.MapGet("/profile", async (HttpContext http, ICustomerProfileService svc, CancellationToken ct) =>
            Results.Ok(await svc.GetProfileAsync(Account(http), ct)));

        me.MapPut("/profile", async (UpdateProfileRequest? body, HttpContext http, ICustomerProfileService svc, CancellationToken ct) =>
        {
            if (body is null) return Results.Json(Error("VALIDATION", "Request body is required."), statusCode: 400);
            var r = await svc.UpdateProfileAsync(Account(http), body, ct);
            return r.Outcome == CustomerOutcome.Ok ? Results.Ok(r.Value) : Invalid(r.Errors);
        });

        me.MapGet("/homes", async (HttpContext http, ICustomerProfileService svc, CancellationToken ct) =>
            Results.Ok(new { homes = await svc.ListHomesAsync(Account(http), ct) }));

        me.MapGet("/homes/{id:guid}", async (Guid id, HttpContext http, ICustomerProfileService svc, CancellationToken ct) =>
        {
            var r = await svc.GetHomeAsync(Account(http), id, ct);
            return r.Outcome == CustomerOutcome.Ok ? Results.Ok(r.Value) : NotFound();
        });

        me.MapPost("/homes", async (HomeRequest? body, HttpContext http, ICustomerProfileService svc, CancellationToken ct) =>
        {
            if (body is null) return Results.Json(Error("VALIDATION", "Request body is required."), statusCode: 400);
            var r = await svc.AddHomeAsync(Account(http), body, ct);
            return r.Outcome == CustomerOutcome.Ok ? Results.Created($"/api/v1/me/homes/{r.Value!.Id}", r.Value) : Invalid(r.Errors);
        });

        me.MapPut("/homes/{id:guid}", async (Guid id, HomeRequest? body, HttpContext http, ICustomerProfileService svc, CancellationToken ct) =>
        {
            if (body is null) return Results.Json(Error("VALIDATION", "Request body is required."), statusCode: 400);
            var r = await svc.UpdateHomeAsync(Account(http), id, body, ct);
            return r.Outcome switch
            {
                CustomerOutcome.Ok => Results.Ok(r.Value),
                CustomerOutcome.NotFound => NotFound(),
                _ => Invalid(r.Errors),
            };
        });

        me.MapDelete("/homes/{id:guid}", async (Guid id, HttpContext http, ICustomerProfileService svc, CancellationToken ct) =>
            await svc.RemoveHomeAsync(Account(http), id, ct) ? Results.NoContent() : NotFound());
    }

    private static async ValueTask<object?> Authenticate(EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        var http = ctx.HttpContext;
        var header = http.Request.Headers.Authorization.ToString();
        if (header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            var svc = http.RequestServices.GetRequiredService<ICustomerProfileService>();
            if (await svc.AuthenticateAsync(header["Bearer ".Length..].Trim(), http.RequestAborted) is { } id)
            {
                http.Items[AccountKey] = id;
                return await next(ctx);
            }
        }
        return Results.Json(Error("UNAUTHENTICATED", "Sign in to continue."), statusCode: StatusCodes.Status401Unauthorized);
    }

    private static Guid Account(HttpContext http) => (Guid)http.Items[AccountKey]!;

    private static IResult NotFound() => Results.Json(Error("NOT_FOUND", "We could not find that home."), statusCode: StatusCodes.Status404NotFound);

    private static IResult Invalid(IReadOnlyDictionary<string, string>? errors) =>
        Results.Json(Error("VALIDATION", "Please fix the fields below.", errors), statusCode: 422);

    private static object Error(string code, string message, object? fields = null) => new { code, message, fields };
}
