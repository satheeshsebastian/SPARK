using Spark.Api.Endpoints;
using Spark.Application.Identity;

namespace Spark.Api.Identity;

/// <summary>POST /auth/register and /auth/signin (contract: identity v1). Generic error bodies; no PII logged.</summary>
public sealed class AccountEndpoints : IEndpointModule
{
    public const string GenericSignInMessage = "Email or password is incorrect.";
    public const string ThrottledMessage = "Too many attempts. Please wait 15 minutes or reset your password.";

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapPost("/auth/register", async (RegisterRequest? body, IAccountService svc, CancellationToken ct) =>
        {
            if (body is null) return Results.Json(Error("VALIDATION", "Request body is required."), statusCode: 400);
            var r = await svc.RegisterAsync(body, ct);
            return r.Outcome switch
            {
                RegisterOutcome.Accepted => Results.Accepted(value: new { message = "Verification email queued." }),
                RegisterOutcome.PasswordPolicy => Results.Json(Error("PASSWORD_POLICY", r.Errors["password"], r.Errors), statusCode: 422),
                _ => Results.Json(Error("VALIDATION", "Please fix the fields below.", r.Errors), statusCode: 422),
            };
        }).AllowAnonymous();

        app.MapPost("/auth/signin", async (SignInRequest? body, IAccountService svc, HttpContext http, CancellationToken ct) =>
        {
            if (body is null) return Results.Json(Error("INVALID_CREDENTIALS", GenericSignInMessage), statusCode: 401);
            var r = await svc.SignInAsync(body, ct);
            switch (r.Outcome)
            {
                case SignInOutcome.Success:
                    return Results.Ok(new { accessToken = r.Tokens!.AccessToken, refreshToken = r.Tokens.RefreshToken, expiresAt = r.Tokens.ExpiresAt });
                case SignInOutcome.Throttled:
                    http.Response.Headers.RetryAfter = r.RetryAfterSeconds?.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    return Results.Json(Error("THROTTLED", ThrottledMessage), statusCode: 429);
                default:
                    return Results.Json(Error("INVALID_CREDENTIALS", GenericSignInMessage), statusCode: 401);
            }
        }).AllowAnonymous();
    }

    private static object Error(string code, string message, object? fields = null) => new { code, message, fields };
}
