namespace QuotesProxy;

/// <summary>
/// The "Proxy" section of configuration. In Azure the values are environment variables
/// (Proxy__ApiBaseUrl, ...) set by infra/resources.bicep. None of them is a secret.
/// </summary>
public sealed class ProxyOptions
{
    public const string SectionName = "Proxy";

    /// <summary>Address of QuotesAPI, e.g. https://ca-quotes-....azurecontainerapps.io</summary>
    public string ApiBaseUrl { get; set; } = string.Empty;

    /// <summary>The client ID of QuotesAPI's app registration: the token is asked for this API only.</summary>
    public string ApiClientId { get; set; } = string.Empty;

    /// <summary>The client ID of the Managed Identity this app runs as.</summary>
    public string ManagedIdentityClientId { get; set; } = string.Empty;

    /// <summary>Addresses of the website that may call this proxy from a browser, separated by commas.</summary>
    public string AllowedOrigins { get; set; } = string.Empty;

    /// <summary>How often one visitor (one IP address) may try to sign in per minute.</summary>
    public int LoginAttemptsPerMinute { get; set; } = 10;

    /// <summary>".default" means: everything this identity is allowed to do in that API.</summary>
    public string ApiScope => $"api://{ApiClientId}/.default";

    // An origin has no "/" at the end, so a trailing one is removed instead of never matching.
    public string[] AllowedOriginList =>
        [.. AllowedOrigins
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(origin => origin.TrimEnd('/'))];

    public bool IsValid() =>
        Uri.TryCreate(ApiBaseUrl, UriKind.Absolute, out var api)
        && api.Scheme == Uri.UriSchemeHttps
        && Guid.TryParse(ApiClientId, out _)
        && Guid.TryParse(ManagedIdentityClientId, out _)
        && LoginAttemptsPerMinute > 0;
}
