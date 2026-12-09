using QuotesApi.Auth;
using QuotesApi.Contracts;
using QuotesApi.Repositories;

namespace QuotesApi.Extensions;

public static class AuthEndpointsExtensions
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/auth/login", LoginAsync);

        return app;
    }

    private static async Task<IResult> LoginAsync(
        LoginRequest request,
        IUserRepository users,
        TokenService tokens,
        CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(request.Email))
            errors["email"] = ["Email is required."];

        if (string.IsNullOrEmpty(request.Password))
            errors["password"] = ["Password is required."];

        if (errors.Count > 0)
            return Results.ValidationProblem(errors);

        var user = await users.GetByEmailAsync(request.Email!, ct);

        if (user is null)
        {
            // Same work and same answer as a wrong password, so the response
            // does not reveal whether this email has an account.
            Passwords.VerifyAgainstDummy(request.Password!);
            return InvalidCredentials();
        }

        if (!Passwords.Verify(request.Password!, user.PasswordHash))
            return InvalidCredentials();

        return Results.Ok(new LoginResponse(
            AccessToken: tokens.CreateAccessToken(user),
            RefreshToken: TokenService.CreateRefreshToken(),
            ExpiresIn: (int)tokens.AccessTokenLifetime.TotalSeconds));
    }

    private static IResult InvalidCredentials() =>
        Results.Problem(
            statusCode: StatusCodes.Status401Unauthorized,
            title: "Login failed",
            detail: "Invalid email or password.");
}
