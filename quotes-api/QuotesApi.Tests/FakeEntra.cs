using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Auth;

namespace QuotesApi.Tests;

/// <summary>
/// Stands in for Microsoft Entra ID in tests, so no test calls the internet.
///
/// The real app downloads Entra's public keys from
/// https://login.microsoftonline.com/{tenant}/v2.0/.well-known/openid-configuration.
/// UseIn gives the Entra scheme that "downloaded" information directly instead: the same
/// issuer, but our own test RSA key. Everything else (the policy scheme, the issuer, audience,
/// algorithm and lifetime checks) is the real app code.
/// </summary>
public sealed class FakeEntra : IDisposable
{
    private readonly RSA _rsa = RSA.Create(2048);

    public FakeEntra()
    {
        SigningKey = new RsaSecurityKey(_rsa) { KeyId = "fake-entra-key" };
    }

    /// <summary>The key Entra would sign with (only this test knows its private part).</summary>
    public RsaSecurityKey SigningKey { get; }

    public void UseIn(IWebHostBuilder builder) =>
        builder.ConfigureServices(services =>
        {
            // Entra signs the users' tokens and the proxy's Managed Identity token with the same keys.
            foreach (var scheme in new[] { AuthSchemes.Entra, AuthSchemes.Proxy })
            {
                services.AddOptions<JwtBearerOptions>(scheme)
                    .Configure<IOptions<EntraOptions>>((bearer, entraOptions) =>
                    {
                        // No Authority: nothing is downloaded. Configuration is what the download
                        // would have returned: the issuer and the public signing key.
                        bearer.Authority = null;
                        var configuration = new OpenIdConnectConfiguration { Issuer = entraOptions.Value.Issuer };
                        configuration.SigningKeys.Add(SigningKey);
                        bearer.Configuration = configuration;
                    });
            }
        });

    /// <summary>The scopes the real app registration exposes (Expose an API in the Azure portal).</summary>
    public const string DefaultScopes = "quotes.read quotes.write";

    /// <summary>
    /// A token shaped like a real Entra v2 access token. By default it is valid for our app;
    /// each parameter makes one thing wrong.
    /// </summary>
    public string CreateToken(
        EntraOptions entra,
        string? issuer = null,
        string? audience = null,
        DateTimeOffset? issuedAt = null,
        TimeSpan? lifetime = null,
        SigningCredentials? signingCredentials = null,
        string? oid = null,
        string scopes = DefaultScopes)
    {
        var now = (issuedAt ?? DateTimeOffset.UtcNow).UtcDateTime;

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = issuer ?? entra.Issuer,
            Audience = audience ?? entra.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = now.Add(lifetime ?? TimeSpan.FromHours(1)),
            // The claims a real Entra v2 access token carries for a signed-in user.
            Claims = new Dictionary<string, object>
            {
                ["tid"] = entra.TenantId,
                // Pass the same oid twice to act as the SAME person in two requests.
                ["oid"] = oid ?? Guid.NewGuid().ToString(),
                // Entra puts the delegated scopes in "scp" as one space-separated string.
                ["scp"] = scopes,
                ["ver"] = "2.0"
            },
            SigningCredentials = signingCredentials
                ?? new SigningCredentials(SigningKey, SecurityAlgorithms.RsaSha256)
        };

        return new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(descriptor);
    }

    /// <summary>
    /// A token shaped like the one Entra gives a Managed Identity: "azp" is the client ID of the
    /// identity, and there is no "scp", because no user is signed in.
    /// </summary>
    public string CreateManagedIdentityToken(
        EntraOptions entra, string clientId, string? audience = null, DateTimeOffset? issuedAt = null)
    {
        var now = (issuedAt ?? DateTimeOffset.UtcNow).UtcDateTime;

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = entra.Issuer,
            Audience = audience ?? entra.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = now.AddHours(1),
            Claims = new Dictionary<string, object>
            {
                ["tid"] = entra.TenantId,
                ["oid"] = Guid.NewGuid().ToString(),
                ["azp"] = clientId,
                ["ver"] = "2.0"
            },
            SigningCredentials = new SigningCredentials(SigningKey, SecurityAlgorithms.RsaSha256)
        };

        return new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(descriptor);
    }

    public void Dispose() => _rsa.Dispose();
}
