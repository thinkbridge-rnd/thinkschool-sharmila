using System.Net;
using Azure.Core;
using Azure.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace QuotesProxy.Tests;

/// <summary>
/// Starts the real proxy in memory. Only two things are replaced: Azure (FakeCredential gives the
/// token) and QuotesAPI (FakeApi answers and remembers what it received). No internet is needed.
/// </summary>
public sealed class ProxyTestApp : IDisposable
{
    public const string WebsiteOrigin = "https://quotes.example.com";
    public const string ApiClientId = "aaaaaaaa-1111-2222-3333-444444444444";

    private readonly WebApplicationFactory<Program> _factory;

    public ProxyTestApp(FakeCredential? credential = null, Action<IWebHostBuilder>? configure = null)
    {
        Credential = credential ?? new FakeCredential();

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Proxy:ApiBaseUrl", "https://api.example.com");
            builder.UseSetting("Proxy:ApiClientId", ApiClientId);
            builder.UseSetting("Proxy:ManagedIdentityClientId", "bbbbbbbb-1111-2222-3333-444444444444");
            // With a "/" at the end, as it is easily copied from a browser.
            builder.UseSetting("Proxy:AllowedOrigins", $"{WebsiteOrigin}/, https://other.example.com");
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<TokenCredential>(Credential);
                services.AddHttpClient(ApiForwarder.HttpClientName)
                    .ConfigurePrimaryHttpMessageHandler(() => Api);
            });
            configure?.Invoke(builder);
        });
    }

    public FakeCredential Credential { get; }

    public FakeApi Api { get; } = new();

    public HttpClient CreateClient() =>
        _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    public void Dispose() => _factory.Dispose();
}

/// <summary>Stands in for Azure: gives a fixed token, or fails when the app has no identity.</summary>
public sealed class FakeCredential : TokenCredential
{
    public const string Token = "managed-identity-token";

    public bool HasNoIdentity { get; init; }

    public string? RequestedScope { get; private set; }

    public override AccessToken GetToken(TokenRequestContext request, CancellationToken ct)
    {
        if (HasNoIdentity)
            throw new CredentialUnavailableException("No managed identity here.");

        RequestedScope = Assert.Single(request.Scopes);
        return new AccessToken(Token, DateTimeOffset.UtcNow.AddHours(1));
    }

    public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext request, CancellationToken ct) =>
        new(GetToken(request, ct));
}

/// <summary>Stands in for QuotesAPI.</summary>
public sealed class FakeApi : HttpMessageHandler
{
    public Func<HttpResponseMessage> Answer { get; set; } = () => new HttpResponseMessage(HttpStatusCode.OK);

    public HttpRequestMessage? Received { get; private set; }

    public string? ReceivedBody { get; private set; }

    public string? HeaderOf(string name) =>
        Received!.Headers.TryGetValues(name, out var values) ? string.Join(" | ", values) : null;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Received = request;
        ReceivedBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
        return Answer();
    }
}
