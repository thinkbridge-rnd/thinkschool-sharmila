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
/// </summary>
public sealed class TokenService
{
    private readonly JwtOptions _options;
    private readonly IClock _clock;
    private readonly SigningCredentials _credentials;
    private readonly JsonWebTokenHandler _handler = new() { SetDefaultTimesOnTokenCreation = false };

    public TokenService(IOptions<JwtOptions> options, IClock clock)
    {
        _options = options.Value;
        _clock = clock;

        // Startup validation (ValidateOnStart) already guarantees a valid 256-bit key.
        var key = new SymmetricSecurityKey(_options.TryGetKeyBytes()!);
        _credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
    }

    public TimeSpan AccessTokenLifetime => TimeSpan.FromMinutes(_options.AccessTokenMinutes);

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
            Issuer = _options.Issuer,
            Audience = _options.Audience,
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
}
