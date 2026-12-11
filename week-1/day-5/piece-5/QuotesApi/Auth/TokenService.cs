using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Models;
using QuotesApi.Time;

namespace QuotesApi.Auth;

/// <summary>
/// Creates the tokens returned by POST /api/auth/login and POST /api/auth/refresh.
/// The JWT classes (JsonWebTokenHandler, SecurityTokenDescriptor) come with the
/// Microsoft.AspNetCore.Authentication.JwtBearer package, the same code that checks the
/// token on every request, so creating and checking use one library.
///
/// OPTIONS: TokenService is a SINGLETON (one instance for the whole app), so it takes
/// IOptionsMonitor&lt;JwtOptions&gt;, the options interface made for singletons:
/// - IOptions&lt;T&gt; would read the values once and never see a change.
/// - IOptionsSnapshot&lt;T&gt; is scoped (one per request), so a singleton cannot use it
///   (ValidateScopes refuses to start the app).
/// - IOptionsMonitor&lt;T&gt;.CurrentValue always has the latest values, and OnChange tells us
///   when appsettings.json changed while the app is running.
/// </summary>
public sealed class TokenService : IDisposable
{
    private readonly IOptionsMonitor<JwtOptions> _options;
    private readonly IClock _clock;
    private readonly string _issuer;
    private readonly string _audience;
    private readonly SigningCredentials _credentials;
    private readonly IDisposable? _changeListener;
    private readonly JsonWebTokenHandler _handler = new() { SetDefaultTimesOnTokenCreation = false };

    public TokenService(IOptionsMonitor<JwtOptions> options, IClock clock, ILogger<TokenService> logger)
    {
        _options = options;
        _clock = clock;

        // Issuer, audience and signing key are read ONCE, on purpose. The JWT check
        // (AddJwtBearer in AuthExtensions) also reads them once at startup. If they changed here
        // while the app runs, new tokens would no longer match what the check expects (401),
        // and a new key would make every token already given out invalid.
        // Changing them needs a restart.
        var startValues = options.CurrentValue;
        _issuer = startValues.Issuer;
        _audience = startValues.Audience;

        // Startup validation (ValidateOnStart) already guarantees a valid 256-bit key.
        var key = new SymmetricSecurityKey(startValues.TryGetKeyBytes()!);
        _credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        // CHANGE NOTIFICATION: runs when the "Jwt" section changes while the app is running
        // (appsettings.json is reloaded automatically when the file is saved).
        // Only the lifetime is logged, never the signing key.
        _changeListener = options.OnChange(changed =>
            logger.LogInformation(
                "Jwt settings changed. New access tokens now last {AccessTokenLifetime}",
                changed.AccessTokenLifetime));
    }

    /// <summary>
    /// Read through CurrentValue on every call, so a new Jwt:AccessTokenLifetime
    /// applies to the next token without restarting the app.
    /// </summary>
    public TimeSpan AccessTokenLifetime => _options.CurrentValue.AccessTokenLifetime;

    /// <param name="scopes">
    /// Space-separated scopes to put in the "scope" claim. Null means the normal set for an
    /// internal user (QuoteScopes.LocalUserDefault). Tests pass fewer scopes to check 403s.
    /// </param>
    public string CreateAccessToken(User user, string? scopes = null)
    {
        // The times come from IClock, not DateTime.UtcNow, so a test can make a token
        // that is already expired by giving it a clock set in the past.
        var now = _clock.UtcNow.UtcDateTime;

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = _issuer,
            Audience = _audience,
            Subject = new ClaimsIdentity(
            [
                new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
                new Claim(JwtRegisteredClaimNames.Email, user.Email),
                // Unique id per token: lets a later piece block (revoke) one token.
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
                // What this token may do. Authentication only proves WHO the caller is;
                // the authorization policies in Program.cs read this claim to decide WHAT they may do.
                new Claim(QuoteScopes.LocalClaimType, scopes ?? QuoteScopes.LocalUserDefault)
            ]),
            IssuedAt = now,
            NotBefore = now,
            Expires = now.Add(AccessTokenLifetime),
            SigningCredentials = _credentials
        };

        return _handler.CreateToken(descriptor);
    }

    /// <summary>
    /// A refresh token is not a JWT: it is just 32 random bytes from a secure random generator.
    /// The client gets this text; the database only ever sees its hash (HashRefreshToken).
    /// </summary>
    public static string CreateRefreshToken() =>
        Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));

    /// <summary>
    /// SHA-256 of the token as 64 hex characters. Not BCrypt like passwords: the token is
    /// already 256 random bits, so it cannot be guessed, and SHA-256 gives the same hash every
    /// time, which lets us find the row by its hash. (BCrypt adds a random salt, so it can't.)
    /// </summary>
    public static string HashRefreshToken(string refreshToken) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(refreshToken)));

    /// <summary>Stops listening for changes. The DI container calls this when the app shuts down.</summary>
    public void Dispose() => _changeListener?.Dispose();
}
