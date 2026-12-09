using System.Security.Claims;

namespace QuotesApi.Auth;

/// <summary>
/// The permissions (scopes) a token can carry for this API, and one place that knows how to read them.
///
/// Our own tokens and Entra tokens store scopes differently:
/// - Our own tokens (TokenService) use the standard OAuth claim name "scope".
/// - Entra ID access tokens use the claim name "scp".
/// In BOTH cases the value is ONE string with the scopes separated by spaces,
/// e.g. "quotes.read quotes.write". That is why RequireClaim("scope", "quotes.write") is not
/// enough: it compares the whole string, so it would fail as soon as a token has two scopes.
/// </summary>
public static class QuoteScopes
{
    public const string Read = "quotes.read";
    public const string Write = "quotes.write";

    /// <summary>
    /// What our own login gives an internal user. There is no per-user permission table yet,
    /// so every internal user gets both scopes. Tests can still make tokens with fewer scopes.
    /// </summary>
    public const string LocalUserDefault = Read + " " + Write;

    /// <summary>Claim name in tokens this API signs itself.</summary>
    public const string LocalClaimType = "scope";

    /// <summary>Claim name in Entra ID access tokens.</summary>
    public const string EntraClaimType = "scp";

    /// <summary>
    /// True when the user's token lists exactly this scope. "quotes.writer" does NOT count
    /// as "quotes.write": the string is split on spaces and each part is compared in full.
    /// </summary>
    public static bool Has(ClaimsPrincipal user, string scope) =>
        user.FindAll(c => c.Type is LocalClaimType or EntraClaimType)
            .SelectMany(c => c.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Any(s => string.Equals(s, scope, StringComparison.Ordinal));
}
