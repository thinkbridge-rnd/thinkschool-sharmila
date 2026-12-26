using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using QuotesApi.Auth;
using QuotesApi.Contracts;

namespace QuotesApi.Tests;

/// <summary>
/// Week 3 day 5: with ProxyAuth:Required = true (as in Azure), the API answers only calls that carry
/// the Managed Identity token of QuotesProxy. FakeEntra stands in for Microsoft.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class ProxyTokenTests
{
    private const string ProxyClientId = "11111111-2222-3333-4444-555555555555";

    private readonly SqlServerFixture _sqlServer;

    public ProxyTokenTests(SqlServerFixture sqlServer)
    {
        _sqlServer = sqlServer;
    }

    private AuthTestApp AppThatRequiresTheProxy(FakeEntra entra) =>
        new(_sqlServer, builder =>
        {
            entra.UseIn(builder);
            builder.UseSetting("ProxyAuth:Required", "true");
            builder.UseSetting("ProxyAuth:ClientId", ProxyClientId);
        });

    private static EntraOptions EntraOf(AuthTestApp app) =>
        app.Factory.Services.GetRequiredService<IOptions<EntraOptions>>().Value;

    private static async Task<HttpStatusCode> GetQuotesWithAsync(AuthTestApp app, string proxyToken)
    {
        using var client = app.Factory.CreateClient();
        client.DefaultRequestHeaders.Add(ProxyTokenMiddleware.HeaderName, proxyToken);
        return (await client.GetAsync("/api/quotes")).StatusCode;
    }

    [Fact]
    public async Task Token_of_the_proxy_can_read_quotes()
    {
        using var entra = new FakeEntra();
        await using var app = AppThatRequiresTheProxy(entra);

        var token = entra.CreateManagedIdentityToken(EntraOf(app), ProxyClientId);

        Assert.Equal(HttpStatusCode.OK, await GetQuotesWithAsync(app, token));
    }

    [Theory]
    [InlineData("/api/quotes")]
    [InlineData("/api/quotes/1")]
    [InlineData("/api/collections/1")]
    public async Task Without_a_proxy_token_every_read_returns_401(string url)
    {
        using var entra = new FakeEntra();
        await using var app = AppThatRequiresTheProxy(entra);
        using var client = app.Factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task Garbage_token_returns_401()
    {
        using var entra = new FakeEntra();
        await using var app = AppThatRequiresTheProxy(entra);

        Assert.Equal(HttpStatusCode.Unauthorized, await GetQuotesWithAsync(app, "not-a-token"));
    }

    [Fact]
    public async Task Expired_token_returns_401()
    {
        using var entra = new FakeEntra();
        await using var app = AppThatRequiresTheProxy(entra);

        var token = entra.CreateManagedIdentityToken(
            EntraOf(app), ProxyClientId, issuedAt: DateTimeOffset.UtcNow.AddHours(-2));

        Assert.Equal(HttpStatusCode.Unauthorized, await GetQuotesWithAsync(app, token));
    }

    [Fact]
    public async Task Token_signed_by_someone_else_returns_401()
    {
        using var entra = new FakeEntra();
        using var attacker = new FakeEntra();   // a different RSA key
        await using var app = AppThatRequiresTheProxy(entra);

        var forged = attacker.CreateManagedIdentityToken(EntraOf(app), ProxyClientId);

        Assert.Equal(HttpStatusCode.Unauthorized, await GetQuotesWithAsync(app, forged));
    }

    [Fact]
    public async Task Token_for_another_API_returns_401()
    {
        using var entra = new FakeEntra();
        await using var app = AppThatRequiresTheProxy(entra);

        var token = entra.CreateManagedIdentityToken(
            EntraOf(app), ProxyClientId, audience: "00000003-0000-0000-c000-000000000000");

        Assert.Equal(HttpStatusCode.Unauthorized, await GetQuotesWithAsync(app, token));
    }

    [Fact]
    public async Task Valid_token_of_another_app_returns_403()
    {
        using var entra = new FakeEntra();
        await using var app = AppThatRequiresTheProxy(entra);

        var token = entra.CreateManagedIdentityToken(EntraOf(app), Guid.NewGuid().ToString());

        Assert.Equal(HttpStatusCode.Forbidden, await GetQuotesWithAsync(app, token));
    }

    [Fact]
    public async Task Proxy_token_in_the_Authorization_header_is_not_accepted()
    {
        using var entra = new FakeEntra();
        await using var app = AppThatRequiresTheProxy(entra);
        using var client = app.Factory.CreateClient();

        // Only X-Proxy-Token counts. Otherwise a user's token could pass as the proxy's token.
        AuthTestApp.UseBearer(client, entra.CreateManagedIdentityToken(EntraOf(app), ProxyClientId));

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/quotes")).StatusCode);
    }

    [Fact]
    public async Task Creating_a_quote_needs_the_proxy_token_and_the_user_token()
    {
        using var entra = new FakeEntra();
        await using var app = AppThatRequiresTheProxy(entra);
        await app.SeedUserAsync();
        using var client = app.Factory.CreateClient();
        var newQuote = new CreateQuoteRequest("Ada Lovelace", "That brain of mine is something more than merely mortal.");

        client.DefaultRequestHeaders.Add(
            ProxyTokenMiddleware.HeaderName, entra.CreateManagedIdentityToken(EntraOf(app), ProxyClientId));

        // The proxy alone is not a user, so it cannot create anything.
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/quotes", newQuote)).StatusCode);

        AuthTestApp.UseBearer(client, (await app.LoginAsync(client)).AccessToken);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/quotes", newQuote)).StatusCode);
    }

    [Fact]
    public async Task Health_stays_open()
    {
        using var entra = new FakeEntra();
        await using var app = AppThatRequiresTheProxy(entra);
        using var client = app.Factory.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
    }

    [Fact]
    public async Task App_refuses_to_start_when_the_check_is_on_without_a_client_id()
    {
        var connectionString = _sqlServer.CreateDatabaseConnectionString();
        try
        {
            using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                AuthTestApp.UseTestSettings(builder, connectionString);
                builder.UseSetting("ProxyAuth:Required", "true");
            });

            var error = Assert.ThrowsAny<OptionsValidationException>(() => factory.CreateClient());
            Assert.Contains("ProxyAuth:ClientId", error.Message);
        }
        finally
        {
            await _sqlServer.DropDatabaseAsync(connectionString);
        }
    }
}
