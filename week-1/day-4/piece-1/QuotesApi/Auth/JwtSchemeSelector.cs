using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace QuotesApi.Auth;

/// <summary>
/// Decides which scheme checks a request, based on the "iss" (issuer) claim of its token.
///
/// The token is only READ here, not validated: anyone can write any "iss" into a token.
/// That is safe because this method only picks WHO checks the token. The chosen scheme then
/// does the full check (signature, issuer, audience, lifetime), so a token with a fake
/// "iss" still fails with 401.
/// </summary>
public static class JwtSchemeSelector
{
    private const string BearerPrefix = "Bearer ";

    // Reading (not creating or validating) a token keeps no state, so one shared instance is fine.
    private static readonly JsonWebTokenHandler Reader = new();

    /// <param name="authorizationHeader">The raw Authorization header, e.g. "Bearer eyJ...".</param>
    /// <param name="entraIssuer">The issuer Entra puts in our tenant's v2 tokens.</param>
    /// <returns>AuthSchemes.Entra for tokens from our Entra tenant, otherwise AuthSchemes.Local.</returns>
    public static string SelectScheme(string? authorizationHeader, string entraIssuer)
    {
        // No token, or not a Bearer token: the local scheme answers with the usual 401.
        if (string.IsNullOrEmpty(authorizationHeader)
            || !authorizationHeader.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase))
            return AuthSchemes.Local;

        var token = authorizationHeader[BearerPrefix.Length..].Trim();

        // Not a JWT at all ("Bearer abc123"): the local scheme refuses it with 401.
        if (!Reader.CanReadToken(token))
            return AuthSchemes.Local;

        string issuer;
        try
        {
            issuer = Reader.ReadJsonWebToken(token).Issuer;
        }
        catch (Exception ex) when (ex is ArgumentException or SecurityTokenException
                                       or System.Text.Json.JsonException or FormatException)
        {
            // Looks like a JWT but cannot be read: 401 from the local scheme, never a 500.
            return AuthSchemes.Local;
        }

        // Exact match only. A token from another Entra tenant has a different "iss",
        // goes to the local scheme, and is refused there.
        return string.Equals(issuer, entraIssuer, StringComparison.Ordinal)
            ? AuthSchemes.Entra
            : AuthSchemes.Local;
    }
}
