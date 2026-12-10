using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Auth;
using QuotesApi.Contracts;

namespace QuotesApi.Tests;

/// <summary>
/// Day 3 piece 1: the API trusts its own JWT (internal callers) AND Entra ID tokens (SPA users),
/// and a policy scheme picks the right check from the token's "iss" claim.
/// FakeEntra replaces only Microsoft's key download; every rule checked here is the real app code.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class EntraAuthTests
{
    private readonly SqlServerFixture _sqlServer;

    public EntraAuthTests(SqlServerFixture sqlServer)
    {
        _sqlServer = sqlServer;
    }

    private static readonly CreateQuoteRequest NewQuote =
        new("Ada Lovelace", "That brain of mine is something more than merely mortal.");

    private static EntraOptions EntraOf(AuthTestApp app) =>
        app.Factory.Services.GetRequiredService<IOptions<EntraOptions>>().Value;

    private static async Task<HttpResponseMessage> PostQuoteWithAsync(AuthTestApp app, string token)
    {
        using var client = app.Factory.CreateClient();
        AuthTestApp.UseBearer(client, token);
        return await client.PostAsJsonAsync("/api/quotes", NewQuote);
    }

    // ---------- Accepted ----------

    [Fact]
    public async Task Valid_Entra_token_can_create_a_quote()
    {
        using var entra = new FakeEntra();
        await using var app = new AuthTestApp(_sqlServer, entra.UseIn);

        var response = await PostQuoteWithAsync(app, entra.CreateToken(EntraOf(app)));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Both_schemes_work_side_by_side_in_the_same_app()
    {
        using var entra = new FakeEntra();
        await using var app = new AuthTestApp(_sqlServer, entra.UseIn);
        await app.SeedUserAsync();

        using var client = app.Factory.CreateClient();
        var login = await app.LoginAsync(client);

        // Internal caller: our own token.
        AuthTestApp.UseBearer(client, login.AccessToken);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/quotes", NewQuote)).StatusCode);

        // SPA user: Entra token.
        AuthTestApp.UseBearer(client, entra.CreateToken(EntraOf(app)));
        Assert.Equal(HttpStatusCode.Created,
            (await client.PostAsJsonAsync("/api/quotes", new CreateQuoteRequest("Alan Kay", "The best way to predict the future is to invent it."))).StatusCode);
    }

    // ---------- Refused: Entra-looking tokens that are wrong ----------

    [Fact]
    public async Task Entra_token_for_another_API_returns_401_with_audience_error()
    {
        using var entra = new FakeEntra();
        await using var app = new AuthTestApp(_sqlServer, entra.UseIn);

        // Correct tenant and signature, but issued for some other API (e.g. Microsoft Graph).
        var token = entra.CreateToken(EntraOf(app), audience: "00000003-0000-0000-c000-000000000000");
        var response = await PostQuoteWithAsync(app, token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var challenge = Assert.Single(response.Headers.WwwAuthenticate).Parameter;
        Assert.Contains("error=\"invalid_token\"", challenge);
        Assert.Contains("audience", challenge);
    }

    [Fact]
    public async Task Token_from_another_Entra_tenant_returns_401()
    {
        using var entra = new FakeEntra();
        await using var app = new AuthTestApp(_sqlServer, entra.UseIn);

        var otherTenant = $"https://login.microsoftonline.com/{Guid.NewGuid()}/v2.0";
        var response = await PostQuoteWithAsync(app, entra.CreateToken(EntraOf(app), issuer: otherTenant));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Expired_Entra_token_returns_401_with_expired_message()
    {
        using var entra = new FakeEntra();
        await using var app = new AuthTestApp(_sqlServer, entra.UseIn);

        // Issued 2 hours ago, valid for 1 hour: expired an hour ago (far past the 1-minute skew).
        var token = entra.CreateToken(EntraOf(app),
            issuedAt: DateTimeOffset.UtcNow.AddHours(-2), lifetime: TimeSpan.FromHours(1));
        var response = await PostQuoteWithAsync(app, token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains("The token expired at", Assert.Single(response.Headers.WwwAuthenticate).Parameter);
    }

    [Fact]
    public async Task Entra_issuer_token_signed_with_a_key_Entra_does_not_publish_returns_401()
    {
        using var entra = new FakeEntra();
        using var attacker = new FakeEntra();   // a different RSA key
        await using var app = new AuthTestApp(_sqlServer, entra.UseIn);

        // Says it is from our tenant, but Entra never signed it.
        var forged = attacker.CreateToken(EntraOf(app));
        var response = await PostQuoteWithAsync(app, forged);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Entra_issuer_token_signed_with_our_own_HS256_key_returns_401()
    {
        using var entra = new FakeEntra();
        await using var app = new AuthTestApp(_sqlServer, entra.UseIn);

        // Someone who knows our internal signing key must not be able to pretend to be Entra:
        // the Entra scheme accepts RS256 with Microsoft's keys only.
        var ourKey = app.Factory.Services.GetRequiredService<IOptions<JwtOptions>>().Value.TryGetKeyBytes()!;
        var forged = entra.CreateToken(EntraOf(app),
            signingCredentials: new SigningCredentials(new SymmetricSecurityKey(ourKey), SecurityAlgorithms.HmacSha256));
        var response = await PostQuoteWithAsync(app, forged);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // ---------- Refused: other wrong tokens ----------

    [Fact]
    public async Task Token_with_our_local_issuer_but_signed_by_the_Entra_key_returns_401()
    {
        using var entra = new FakeEntra();
        await using var app = new AuthTestApp(_sqlServer, entra.UseIn);

        // "iss": "QuotesApi" sends it to the local scheme, which accepts only our HS256 key.
        var jwt = app.Factory.Services.GetRequiredService<IOptions<JwtOptions>>().Value;
        var token = entra.CreateToken(EntraOf(app), issuer: jwt.Issuer, audience: jwt.Audience);
        var response = await PostQuoteWithAsync(app, token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Token_from_an_unknown_issuer_returns_401()
    {
        using var entra = new FakeEntra();
        await using var app = new AuthTestApp(_sqlServer, entra.UseIn);

        var response = await PostQuoteWithAsync(app,
            entra.CreateToken(EntraOf(app), issuer: "https://evil.example.com"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("abc123")]                 // not a JWT at all
    [InlineData("aaa.bbb.ccc")]            // three parts, but not Base64 JSON
    [InlineData("")]                       // "Bearer " with nothing after it
    public async Task Garbage_token_returns_401_not_500(string garbage)
    {
        using var entra = new FakeEntra();
        await using var app = new AuthTestApp(_sqlServer, entra.UseIn);
        using var client = app.Factory.CreateClient();

        // Set the raw header so even invalid values are sent as they are.
        client.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", $"Bearer {garbage}");
        var response = await client.PostAsJsonAsync("/api/quotes", NewQuote);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task No_token_still_returns_401_with_a_single_Bearer_challenge()
    {
        using var entra = new FakeEntra();
        await using var app = new AuthTestApp(_sqlServer, entra.UseIn);
        using var client = app.Factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/quotes", NewQuote);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        // One challenge only: the selector forwards the challenge to ONE scheme, not both.
        Assert.Equal("Bearer", Assert.Single(response.Headers.WwwAuthenticate).Scheme);
    }

    [Fact]
    public async Task GET_quotes_stays_open_without_a_token()
    {
        using var entra = new FakeEntra();
        await using var app = new AuthTestApp(_sqlServer, entra.UseIn);
        using var client = app.Factory.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/quotes")).StatusCode);
    }

    // ---------- Configuration ----------

    [Theory]
    [InlineData("Entra:TenantId", "")]
    [InlineData("Entra:TenantId", "not-a-guid")]
    [InlineData("Entra:ClientId", "")]
    [InlineData("Entra:Audience", "")]
    [InlineData("Entra:Instance", "http://login.microsoftonline.com/")]   // not https
    public async Task App_refuses_to_start_with_wrong_Entra_settings(string key, string value)
    {
        var connectionString = _sqlServer.CreateDatabaseConnectionString();
        try
        {
            using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                AuthTestApp.UseTestSettings(builder, connectionString);
                builder.UseSetting(key, value);
            });

            var error = Assert.ThrowsAny<OptionsValidationException>(() => factory.CreateClient());
            Assert.Contains("Entra:", error.Message);
        }
        finally
        {
            await _sqlServer.DropDatabaseAsync(connectionString);
        }
    }
}

/// <summary>
/// The selector on its own, without HTTP: which scheme does each kind of header go to?
/// </summary>
public class JwtSchemeSelectorTests
{
    private const string EntraIssuer = "https://login.microsoftonline.com/f9c811f3-cca4-46d0-8029-7887ef73e02f/v2.0";

    private static string UnsignedTokenWithIssuer(string issuer) =>
        // The selector only reads "iss"; signing does not matter for choosing the scheme.
        new JsonWebTokenHandler().CreateToken(
            $$"""{"iss":"{{issuer}}","aud":"x","exp":{{DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds()}}}""");

    [Fact]
    public void Token_with_our_Entra_issuer_goes_to_Entra() =>
        Assert.Equal(AuthSchemes.Entra,
            JwtSchemeSelector.SelectScheme($"Bearer {UnsignedTokenWithIssuer(EntraIssuer)}", EntraIssuer));

    [Fact]
    public void Lowercase_bearer_prefix_is_accepted() =>
        Assert.Equal(AuthSchemes.Entra,
            JwtSchemeSelector.SelectScheme($"bearer {UnsignedTokenWithIssuer(EntraIssuer)}", EntraIssuer));

    [Theory]
    [InlineData("QuotesApi")]                                                              // our own tokens
    [InlineData("https://login.microsoftonline.com/11111111-1111-1111-1111-111111111111/v2.0")] // another tenant
    [InlineData("https://sts.windows.net/f9c811f3-cca4-46d0-8029-7887ef73e02f/")]          // v1 token of our tenant
    [InlineData("https://evil.example.com")]
    public void Any_other_issuer_goes_to_Local(string issuer) =>
        Assert.Equal(AuthSchemes.Local,
            JwtSchemeSelector.SelectScheme($"Bearer {UnsignedTokenWithIssuer(issuer)}", EntraIssuer));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Basic dXNlcjpwYXNz")]
    [InlineData("Bearer abc123")]
    [InlineData("Bearer aaa.bbb.ccc")]
    public void Missing_or_unreadable_header_goes_to_Local(string? header) =>
        Assert.Equal(AuthSchemes.Local, JwtSchemeSelector.SelectScheme(header, EntraIssuer));
}
