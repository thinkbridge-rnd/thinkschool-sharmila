namespace QuotesApi.Auth;

/// <summary>Names of the authentication schemes registered in AuthExtensions.</summary>
public static class AuthSchemes
{
    /// <summary>Tokens this API signs itself (POST /api/auth/login). For internal callers.</summary>
    public const string Local = "LocalJwt";

    /// <summary>Tokens signed by Microsoft Entra ID. For SPA / customer-facing users.</summary>
    public const string Entra = "EntraJwt";

    /// <summary>
    /// The Managed Identity token of QuotesProxy. Also signed by Entra ID, but it comes in its own
    /// header and says which APP is calling, not which user (see ProxyTokenMiddleware).
    /// </summary>
    public const string Proxy = "ProxyJwt";

    /// <summary>
    /// The default scheme. It checks nothing itself: it only looks at the token's issuer
    /// and forwards the request to Local or Entra (see JwtSchemeSelector).
    /// </summary>
    public const string Selector = "JwtSelector";
}
