using QuotesApi.Auth;
using QuotesApi.Contracts;
using QuotesApi.Models;
using QuotesApi.Repositories;
using QuotesApi.Telemetry;
using QuotesApi.Validation;

namespace QuotesApi.Extensions;

public static class AuthEndpointsExtensions
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/auth/login", LoginAsync);

        // Refresh and logout do NOT need an access token: the refresh token in the body is the
        // proof. (When the client refreshes, its access token has usually already expired.)
        app.MapPost("/api/auth/refresh", RefreshAsync);
        app.MapPost("/api/auth/logout", LogoutAsync);

        return app;
    }

    private static async Task<IResult> LoginAsync(
        LoginRequest request,
        IUserRepository users,
        RefreshTokenService refreshTokens,
        CancellationToken ct)
    {
        // The rules live in LoginRequestValidator, so they can be unit tested on their own.
        var errors = LoginRequestValidator.Validate(request);
        if (errors.Count > 0)
            return Results.ValidationProblem(errors);

        var user = await users.GetByEmailAsync(request.Email!, ct);

        if (!VerifyPassword(user, request.Password!))
            return InvalidCredentials();

        // Mints the access token AND saves the refresh token's hash in the RefreshTokens table.
        // user is not null here: VerifyPassword returns false for an unknown email.
        return Results.Ok(await refreshTokens.IssueAsync(user!, ct));
    }

    /// <summary>
    /// The BCrypt check, wrapped in a custom span called "verify-password".
    /// BCrypt is slow on purpose (about a quarter of a second) and is plain CPU work, so no
    /// automatic instrumentation sees it: without this span it would be an unnamed gap
    /// in the login trace, between the user lookup query and the refresh token insert.
    /// It is a separate method so the span ends right after the check; the database work
    /// that follows in LoginAsync is not counted inside it.
    /// </summary>
    private static bool VerifyPassword(User? user, string password)
    {
        // "using" ends the span (and records its duration) when this method returns.
        // activity is null when nothing listens to the source, hence the "?." below.
        using var activity = QuotesTelemetry.Source.StartActivity("verify-password");

        // Tags are extra details shown on the span. Only the user id is added,
        // never the email or the password: many people can read traces.
        activity?.SetTag("auth.user_found", user is not null);

        if (user is null)
        {
            // Same work and same answer as a wrong password, so the response
            // does not reveal whether this email has an account.
            Passwords.VerifyAgainstDummy(password);
            activity?.SetTag("auth.result", "failure");
            return false;
        }

        activity?.SetTag("user.id", user.Id);

        var valid = Passwords.Verify(password, user.PasswordHash);
        activity?.SetTag("auth.result", valid ? "success" : "failure");
        return valid;
    }

    private static async Task<IResult> RefreshAsync(
        RefreshRequest request,
        RefreshTokenService refreshTokens,
        CancellationToken ct)
    {
        var errors = RefreshRequestValidator.Validate(request);
        if (errors.Count > 0)
            return Results.ValidationProblem(errors);

        var pair = await refreshTokens.RefreshAsync(request.RefreshToken!, ct);

        // One answer for unknown, expired, revoked and reused tokens, so the response
        // does not tell an attacker which of them it was.
        return pair is null
            ? Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Refresh failed",
                detail: "The refresh token is invalid, expired or revoked. Please log in again.")
            : Results.Ok(pair);
    }

    private static async Task<IResult> LogoutAsync(
        RefreshRequest request,
        RefreshTokenService refreshTokens,
        CancellationToken ct)
    {
        var errors = RefreshRequestValidator.Validate(request);
        if (errors.Count > 0)
            return Results.ValidationProblem(errors);

        await refreshTokens.RevokeAsync(request.RefreshToken!, ct);

        // 204 even for an unknown token: logging out twice is not an error.
        // Note: the access token keeps working until it expires (at most 15 minutes).
        return Results.NoContent();
    }

    private static IResult InvalidCredentials() =>
        Results.Problem(
            statusCode: StatusCodes.Status401Unauthorized,
            title: "Login failed",
            detail: "Invalid email or password.");
}
