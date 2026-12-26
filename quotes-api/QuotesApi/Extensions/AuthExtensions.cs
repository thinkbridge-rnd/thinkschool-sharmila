using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Auth;
using QuotesApi.Repositories;
using QuotesApi.Resilience;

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
            .Validate(o => o.AccessTokenLifetime > TimeSpan.Zero,
                "Jwt:AccessTokenLifetime must be greater than 0 (for example \"00:15:00\").")
            .Validate(o => o.RefreshTokenLifetime > TimeSpan.Zero,
                "Jwt:RefreshTokenLifetime must be greater than 0 (for example \"7.00:00:00\").")
            .ValidateOnStart();

        // Read the "Entra" section the same way: wrong IDs stop the app at startup.
        services.AddOptions<EntraOptions>()
            .Bind(configuration.GetSection(EntraOptions.SectionName))
            .Validate(o => o.IsValid(),
                "Entra:TenantId and Entra:ClientId must be GUIDs, Entra:Audience is required, " +
                "and Entra:Instance must be an https address.")
            .ValidateOnStart();

        // Read the "ProxyAuth" section. Turned on without a client ID, the app does not start.
        services.AddOptions<ProxyAuthOptions>()
            .Bind(configuration.GetSection(ProxyAuthOptions.SectionName))
            .Validate(o => o.IsValid(),
                "ProxyAuth:ClientId must be the client ID (a GUID) of the proxy's Managed Identity " +
                "when ProxyAuth:Required is true.")
            .ValidateOnStart();

        // SINGLETON: TokenService only holds the options, the clock and the signing key.
        // It reads JwtOptions through IOptionsMonitor, the options interface made for singletons
        // (see TokenService).
        services.AddSingleton<TokenService>();

        // SCOPED: it holds the DbContext, which is scoped.
        services.AddScoped<IUserRepository, UserRepository>();

        // SCOPED: it holds the DbContext, which is scoped.
        services.AddScoped<RefreshTokenService>();

        // Two ways to prove who you are, plus a "selector" that is the default:
        // - Local: tokens this API signs itself (internal callers).
        // - Entra: tokens Microsoft Entra ID signs (SPA / customer-facing users).
        // - Selector: reads the token's "iss" claim and forwards to Local or Entra.
        services.AddAuthentication(AuthSchemes.Selector)
            .AddPolicyScheme(AuthSchemes.Selector, "Local or Entra JWT", policy =>
            {
                policy.ForwardDefaultSelector = context =>
                {
                    var entra = context.RequestServices.GetRequiredService<IOptions<EntraOptions>>().Value;
                    return JwtSchemeSelector.SelectScheme(context.Request.Headers.Authorization, entra.Issuer);
                };
            })
            .AddJwtBearer(AuthSchemes.Local)
            .AddJwtBearer(AuthSchemes.Entra)
            // Never picked by the selector: only ProxyTokenMiddleware asks for it, by name.
            .AddJwtBearer(AuthSchemes.Proxy);

        // LOCAL scheme: unchanged from Day 2.
        // The bearer options are filled in from JwtOptions when they are first needed,
        // so tests can change Jwt:* settings and the real checks use the new values.
        services.AddOptions<JwtBearerOptions>(AuthSchemes.Local)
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

        // RESILIENCE (Day 5 piece 6): the HttpClient the Entra scheme downloads its metadata and
        // keys with. It retries, times out and has a circuit breaker (see EntraMetadataResilience).
        services.AddEntraMetadataHttpClient();

        // ENTRA scheme: trusts tokens that Microsoft Entra ID issued for this API.
        services.AddEntraTokenChecks(AuthSchemes.Entra);

        // PROXY scheme: exactly the same checks, because Entra ID signs Managed Identity tokens too.
        // Only the place of the token is different: its own header instead of Authorization.
        services.AddEntraTokenChecks(AuthSchemes.Proxy);
        services.Configure<JwtBearerOptions>(AuthSchemes.Proxy, bearer =>
            bearer.Events = new JwtBearerEvents
            {
                OnMessageReceived = context =>
                {
                    var token = context.Request.Headers[ProxyTokenMiddleware.HeaderName].ToString();
                    if (string.IsNullOrWhiteSpace(token))
                        // Stop here. Without NoResult the handler would read the Authorization
                        // header, and a USER's token could pass as the proxy's token.
                        context.NoResult();
                    else
                        context.Token = token;

                    return Task.CompletedTask;
                }
            });

        // Authorization (the policies) is set up in Program.cs, apart from authentication:
        // this method answers "who is calling?", the policies answer "can they do this?".

        return services;
    }

    /// <summary>The checks for a token signed by Entra ID, used by the Entra and the Proxy scheme.</summary>
    private static void AddEntraTokenChecks(this IServiceCollection services, string scheme)
    {
        services.AddOptions<JwtBearerOptions>(scheme)
            .Configure<IOptions<EntraOptions>, IHttpClientFactory>((bearer, entraOptions, httpClientFactory) =>
            {
                var entra = entraOptions.Value;

                // The metadata and key download goes through the resilient "entra-metadata" client
                // instead of the plain HttpClient the handler would create by itself.
                // (The handler only creates its own client when Backchannel is null.)
                bearer.Backchannel = httpClientFactory.CreateClient(EntraMetadataResilience.ClientName);

                // https://login.microsoftonline.com/{tenant}/v2.0
                // There is no shared secret here. On the first Entra request the handler downloads
                // {Authority}/.well-known/openid-configuration and the PUBLIC keys it lists, and
                // checks the token's signature with them. When Microsoft rotates its keys, the
                // handler downloads the new ones by itself.
                bearer.Authority = entra.Authority;

                bearer.MapInboundClaims = false;
                bearer.IncludeErrorDetails = true;

                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    // Only our tenant: a token from another company's Entra is refused.
                    ValidateIssuer = true,
                    ValidIssuer = entra.Issuer,

                    // Only tokens meant for THIS API (aud = our client ID). A real Entra token
                    // for another API (e.g. Microsoft Graph) is refused.
                    ValidateAudience = true,
                    ValidAudience = entra.Audience,

                    ValidateIssuerSigningKey = true,
                    // Entra signs access tokens with RS256. Accepting only RS256 means a token
                    // that says "alg": "HS256" (signed with some shared secret) is refused here.
                    ValidAlgorithms = [SecurityAlgorithms.RsaSha256],

                    ValidateLifetime = true,
                    RequireExpirationTime = true,
                    // Microsoft's clock and this server's clock are different machines, so allow
                    // 1 minute of difference (not the default 5).
                    ClockSkew = TimeSpan.FromMinutes(1)
                };
            });
    }
}
