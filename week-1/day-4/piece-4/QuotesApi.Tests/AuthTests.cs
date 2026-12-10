using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Options;
using QuotesApi.Auth;
using QuotesApi.Contracts;

namespace QuotesApi.Tests;

/// <summary>
/// The three checks the task asks for (no token, valid token, expired token),
/// plus the login endpoint and a few ways a token can be wrong.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class AuthTests
{
    private readonly SqlServerFixture _sqlServer;

    public AuthTests(SqlServerFixture sqlServer)
    {
        _sqlServer = sqlServer;
    }

    private static readonly CreateQuoteRequest NewQuote =
        new("Grace Hopper", "The most dangerous phrase is: we've always done it this way.");

    // ---------- The three required checks ----------

    [Fact]
    public async Task POST_quote_without_a_token_returns_401()
    {
        await using var app = new AuthTestApp(_sqlServer);
        using var client = app.Factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/quotes", NewQuote);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        // No token at all: the server just says which scheme to use.
        Assert.Equal("Bearer", Assert.Single(response.Headers.WwwAuthenticate).Scheme);
    }

    [Fact]
    public async Task POST_quote_with_a_valid_token_succeeds()
    {
        await using var app = new AuthTestApp(_sqlServer);
        await app.SeedUserAsync();
        using var client = app.Factory.CreateClient();

        var login = await app.LoginAsync(client);
        AuthTestApp.UseBearer(client, login.AccessToken);

        var response = await client.PostAsJsonAsync("/api/quotes", NewQuote);

        // The task says "200": this endpoint creates something, so its success code is 201 Created.
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task POST_quote_with_an_expired_token_returns_401_with_invalid_token_header()
    {
        await using var app = new AuthTestApp(_sqlServer);
        using var client = app.Factory.CreateClient();

        // Issued an hour ago with a 15-minute lifetime: expired 45 minutes ago.
        var expired = app.CreateTokenAt(DateTimeOffset.UtcNow.AddHours(-1));
        AuthTestApp.UseBearer(client, expired);

        var response = await client.PostAsJsonAsync("/api/quotes", NewQuote);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

        // Expected header: Bearer error="invalid_token", error_description="The token expired at '...'"
        var challenge = Assert.Single(response.Headers.WwwAuthenticate);
        Assert.Equal("Bearer", challenge.Scheme);
        Assert.Contains("error=\"invalid_token\"", challenge.Parameter);
        Assert.Contains("The token expired at", challenge.Parameter);
    }

    // ---------- Login ----------

    [Fact]
    public async Task Login_with_correct_password_returns_access_refresh_and_expires_in()
    {
        await using var app = new AuthTestApp(_sqlServer);
        await app.SeedUserAsync();
        using var client = app.Factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/login",
            new LoginRequest(AuthTestApp.Email, AuthTestApp.Password));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        // Check the exact JSON names the task asks for.
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        var accessToken = root.GetProperty("access_token").GetString();
        var refreshToken = root.GetProperty("refresh_token").GetString();
        Assert.Equal(15 * 60, root.GetProperty("expires_in").GetInt32());

        Assert.Equal(3, accessToken!.Split('.').Length);   // header.payload.signature
        Assert.False(string.IsNullOrWhiteSpace(refreshToken));
        Assert.NotEqual(accessToken, refreshToken);
    }

    [Fact]
    public async Task Login_email_is_not_case_sensitive()
    {
        await using var app = new AuthTestApp(_sqlServer);
        await app.SeedUserAsync();
        using var client = app.Factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/login",
            new LoginRequest("  TESTER@Example.com ", AuthTestApp.Password));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData(AuthTestApp.Email, "wrong password")]
    [InlineData("nobody@example.com", AuthTestApp.Password)]
    public async Task Login_with_wrong_password_or_unknown_email_returns_the_same_401(string email, string password)
    {
        await using var app = new AuthTestApp(_sqlServer);
        await app.SeedUserAsync();
        using var client = app.Factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains("Invalid email or password.", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Login_without_email_or_password_returns_400()
    {
        await using var app = new AuthTestApp(_sqlServer);
        using var client = app.Factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("", ""));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public void Password_is_stored_as_a_BCrypt_hash_not_as_text()
    {
        var hash = Passwords.Hash(AuthTestApp.Password);

        Assert.StartsWith("$2", hash);   // BCrypt format
        Assert.Equal(60, hash.Length);
        Assert.DoesNotContain(AuthTestApp.Password, hash);
        Assert.NotEqual(hash, Passwords.Hash(AuthTestApp.Password));   // random salt each time
        Assert.True(Passwords.Verify(AuthTestApp.Password, hash));
    }

    // ---------- GET stays open, DELETE is locked ----------

    [Fact]
    public async Task GET_quotes_works_without_a_token()
    {
        await using var app = new AuthTestApp(_sqlServer);
        using var client = app.Factory.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/quotes")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/quotes/999")).StatusCode);
    }

    [Fact]
    public async Task DELETE_quote_needs_a_token()
    {
        await using var app = new AuthTestApp(_sqlServer);
        await app.SeedUserAsync();
        using var client = app.Factory.CreateClient();

        var login = await app.LoginAsync(client);
        AuthTestApp.UseBearer(client, login.AccessToken);
        var created = await (await client.PostAsJsonAsync("/api/quotes", NewQuote))
            .Content.ReadFromJsonAsync<QuoteResponse>();

        client.DefaultRequestHeaders.Authorization = null;
        var withoutToken = await client.DeleteAsync($"/api/quotes/{created!.Id}");
        Assert.Equal(HttpStatusCode.Unauthorized, withoutToken.StatusCode);

        AuthTestApp.UseBearer(client, login.AccessToken);
        var withToken = await client.DeleteAsync($"/api/quotes/{created.Id}");
        Assert.Equal(HttpStatusCode.NoContent, withToken.StatusCode);
    }

    // ---------- Other bad tokens ----------

    [Fact]
    public async Task Token_signed_with_a_different_key_returns_401()
    {
        await using var app = new AuthTestApp(_sqlServer);
        using var client = app.Factory.CreateClient();
        AuthTestApp.UseBearer(client, app.CreateTokenWithWrongKey());

        var response = await client.PostAsJsonAsync("/api/quotes", NewQuote);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains("error=\"invalid_token\"", Assert.Single(response.Headers.WwwAuthenticate).Parameter);
    }

    [Fact]
    public async Task Token_one_second_past_expiry_is_refused_because_ClockSkew_is_zero()
    {
        await using var app = new AuthTestApp(_sqlServer);
        using var client = app.Factory.CreateClient();

        // Expired 1 second ago. With the default 5-minute ClockSkew this would still pass.
        var token = app.CreateTokenAt(DateTimeOffset.UtcNow.AddMinutes(-15).AddSeconds(-1));
        AuthTestApp.UseBearer(client, token);

        var response = await client.PostAsJsonAsync("/api/quotes", NewQuote);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // ---------- The key comes from configuration ----------

    [Theory]
    [InlineData(null)]                         // not set at all
    [InlineData("dG9vLXNob3J0")]               // Base64 of "too-short": only 9 bytes
    [InlineData("this is not base64 !!!")]
    public async Task App_refuses_to_start_without_a_valid_256_bit_key(string? key)
    {
        var connectionString = _sqlServer.CreateDatabaseConnectionString();
        try
        {
            // "Production" so the developer's own user-secrets are not loaded into this test.
            using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Production");
                builder.UseSetting("ConnectionStrings:Quotes", connectionString);
                if (key is not null)
                    builder.UseSetting("Jwt:SigningKey", key);
            });

            var error = Assert.ThrowsAny<OptionsValidationException>(() => factory.CreateClient());
            Assert.Contains("Jwt:SigningKey", error.Message);
        }
        finally
        {
            await _sqlServer.DropDatabaseAsync(connectionString);
        }
    }
}
