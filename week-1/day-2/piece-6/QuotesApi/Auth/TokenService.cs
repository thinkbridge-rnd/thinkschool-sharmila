using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Models;
using QuotesApi.Time;

namespace QuotesApi.Auth;

/// <summary>
/// Creates the tokens returned by POST /api/auth/login.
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

    public string CreateAccessToken(User user)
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
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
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
    /// There is no refresh endpoint in this piece (only login was asked for).
    /// </summary>
    public static string CreateRefreshToken() =>
        Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
}
