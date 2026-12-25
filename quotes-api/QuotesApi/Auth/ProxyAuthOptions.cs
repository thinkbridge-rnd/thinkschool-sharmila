namespace QuotesApi.Auth;

/// <summary>
/// The "ProxyAuth" section of configuration: must every /api call come through QuotesProxy?
///
/// The website (quotes-web) runs in the browser, and a browser cannot have a Managed Identity.
/// So the website calls QuotesProxy, and QuotesProxy calls this API with a token that Entra ID
/// gave to its Managed Identity. Neither value here is a secret.
/// </summary>
public sealed class ProxyAuthOptions
{
    public const string SectionName = "ProxyAuth";

    /// <summary>
    /// False by default, so local development and the tests work without a proxy.
    /// Set to true in Azure (infra/resources.bicep).
    /// </summary>
    public bool Required { get; set; }

    /// <summary>
    /// The client ID of the proxy's Managed Identity. Any identity in our tenant can ask Entra for
    /// a token for this API, so a valid token is not enough: it must belong to the proxy.
    /// </summary>
    public string ClientId { get; set; } = string.Empty;

    /// <summary>When the check is on, the API must know which identity to accept.</summary>
    public bool IsValid() => !Required || Guid.TryParse(ClientId, out _);
}
