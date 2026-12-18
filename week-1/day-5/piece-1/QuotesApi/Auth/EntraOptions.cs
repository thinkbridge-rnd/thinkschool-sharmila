namespace QuotesApi.Auth;

/// <summary>
/// The "Entra" section of configuration: the Microsoft Entra ID (Azure AD) app registration
/// that customer-facing callers (for example a SPA) get their tokens from.
/// None of these values is a secret. This API only checks tokens and never asks Entra
/// for one, so it needs no client secret.
/// </summary>
public sealed class EntraOptions
{
    public const string SectionName = "Entra";

    /// <summary>The Microsoft login address. Only changes for national clouds.</summary>
    public string Instance { get; set; } = "https://login.microsoftonline.com/";

    /// <summary>Directory (tenant) ID from the app registration's Overview page.</summary>
    public string TenantId { get; set; } = string.Empty;

    /// <summary>Application (client) ID from the app registration's Overview page.</summary>
    public string ClientId { get; set; } = string.Empty;

    /// <summary>
    /// The "aud" claim Entra puts in v2 access tokens for this API. For v2 tokens this is
    /// the client ID (not the api://... URI), because the app registration has
    /// requestedAccessTokenVersion = 2 in its manifest.
    /// </summary>
    public string Audience { get; set; } = string.Empty;

    /// <summary>https://login.microsoftonline.com/{tenant}/v2.0</summary>
    public string Authority => $"{Instance.TrimEnd('/')}/{TenantId}/v2.0";

    /// <summary>
    /// For v2 tokens the "iss" claim is exactly the Authority address. The policy scheme
    /// compares a token's "iss" with this value to decide that it is an Entra token.
    /// </summary>
    public string Issuer => Authority;

    /// <summary>True when the tenant and client IDs are GUIDs and the audience is set.</summary>
    public bool IsValid() =>
        Guid.TryParse(TenantId, out _)
        && Guid.TryParse(ClientId, out _)
        && !string.IsNullOrWhiteSpace(Audience)
        && Uri.TryCreate(Instance, UriKind.Absolute, out var instance)
        && instance.Scheme == Uri.UriSchemeHttps;
}
