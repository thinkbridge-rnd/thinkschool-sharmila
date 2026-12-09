using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Auth;
using QuotesApi.Repositories;

namespace QuotesApi.Extensions;

public static class AuthExtensions
{
    public static IServiceCollection AddJwtAuthentication(
        this IServiceCollection services, IConfiguration configuration)
    {
        // Read the "Jwt" section and refuse to start if it is wrong. A missing or short key
        // stops the app at startup instead of failing on the first login.
        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .Validate(o => o.TryGetKeyBytes() is not null,
                "Jwt:SigningKey must be Base64 text of at least 32 random bytes (256 bits). " +
                "Set it with 'dotnet user-secrets set Jwt:SigningKey <key>' or the Jwt__SigningKey environment variable.")
            .Validate(o => !string.IsNullOrWhiteSpace(o.Issuer) && !string.IsNullOrWhiteSpace(o.Audience),
                "Jwt:Issuer and Jwt:Audience are required.")
            .Validate(o => o.AccessTokenMinutes > 0,
                "Jwt:AccessTokenMinutes must be greater than 0.")
            .Validate(o => o.RefreshTokenDays > 0,
                "Jwt:RefreshTokenDays must be greater than 0.")
            .ValidateOnStart();

        // SINGLETON: TokenService only holds the options, the clock and the signing key,
        // all of which are themselves singletons and never change.
        services.AddSingleton<TokenService>();

        // SCOPED: it holds the DbContext, which is scoped.
        services.AddScoped<IUserRepository, UserRepository>();

        // SCOPED: it holds the DbContext, which is scoped.
        services.AddScoped<RefreshTokenService>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer();

        // The bearer options are filled in from JwtOptions when they are first needed,
        // so tests can change Jwt:* settings and the real checks use the new values.
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((bearer, jwtOptions) =>
            {
                var jwt = jwtOptions.Value;

                // Keep the claim names as they are in the token ("sub", "email"),
                // instead of renaming them to long Microsoft URLs.
                bearer.MapInboundClaims = false;

                // Puts the reason in the WWW-Authenticate header, e.g.
                // Bearer error="invalid_token", error_description="The token expired at '...'"
                bearer.IncludeErrorDetails = true;

                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,

                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,

                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(jwt.TryGetKeyBytes()!),
                    // Only HS256 is accepted, so a token that says "alg": "none"
                    // or uses another algorithm is refused.
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],

                    ValidateLifetime = true,
                    RequireExpirationTime = true,
                    // The default is 5 minutes of grace after "exp". Zero means a token
                    // stops working exactly when it expires.
                    ClockSkew = TimeSpan.Zero
                };
            });

        services.AddAuthorization();

        return services;
    }
}
