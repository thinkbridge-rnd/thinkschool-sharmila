using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Logging;
using QuotesApi.Auth;
using QuotesApi.Contracts;

namespace QuotesApi.Tests;

/// <summary>
/// Piece 7: refresh tokens that are stored (hashed), single-use and rotated,
/// revoked on logout, and reuse detection that revokes the whole family.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class RefreshTokenTests
{
    private readonly SqlServerFixture _sqlServer;

    public RefreshTokenTests(SqlServerFixture sqlServer)
    {
        _sqlServer = sqlServer;
    }

    private static readonly CreateQuoteRequest NewQuote =
        new("Ada Lovelace", "That brain of mine is something more than merely mortal.");

    // ---------- Login stores the refresh token ----------

    [Fact]
    public async Task Login_stores_only_the_hash_of_the_refresh_token_with_a_7_day_expiry()
    {
        await using var app = new AuthTestApp(_sqlServer);
        await app.SeedUserAsync();
        using var client = app.Factory.CreateClient();

        var before = DateTimeOffset.UtcNow;
        var login = await app.LoginAsync(client);

        var row = await app.FindRefreshTokenRowAsync(login.RefreshToken);

        Assert.NotNull(row);
        Assert.Equal(64, row.Token.Length);                     // SHA-256 as hex
        Assert.NotEqual(login.RefreshToken, row.Token);         // the token itself is not stored
        Assert.Null(row.RevokedAt);
        Assert.Null(row.ReplacedByToken);
        Assert.InRange(row.ExpiresAt, before.AddDays(7).AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(7).AddMinutes(1));
    }

    [Fact]
    public async Task Access_token_still_lasts_15_minutes()
    {
        await using var app = new AuthTestApp(_sqlServer);
        await app.SeedUserAsync();
        using var client = app.Factory.CreateClient();

        var login = await app.LoginAsync(client);

        Assert.Equal(15 * 60, login.ExpiresIn);
    }

    // ---------- Refresh: rotate ----------

    [Fact]
    public async Task Refresh_returns_a_new_pair_and_revokes_the_old_token_with_a_link_to_the_new_one()
    {
        await using var app = new AuthTestApp(_sqlServer);
        await app.SeedUserAsync();
        using var client = app.Factory.CreateClient();
        var login = await app.LoginAsync(client);

        var response = await AuthTestApp.RefreshAsync(client, login.RefreshToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var pair = (await response.Content.ReadFromJsonAsync<LoginResponse>())!;
        Assert.NotEqual(login.RefreshToken, pair.RefreshToken);
        Assert.NotEqual(login.AccessToken, pair.AccessToken);
        Assert.Equal(15 * 60, pair.ExpiresIn);

        var oldRow = await app.FindRefreshTokenRowAsync(login.RefreshToken);
        Assert.NotNull(oldRow!.RevokedAt);
        Assert.Equal(TokenService.HashRefreshToken(pair.RefreshToken), oldRow.ReplacedByToken);

        var newRow = await app.FindRefreshTokenRowAsync(pair.RefreshToken);
        Assert.Null(newRow!.RevokedAt);
    }

    [Fact]
    public async Task New_access_token_from_refresh_works_on_a_protected_endpoint()
    {
        await using var app = new AuthTestApp(_sqlServer);
        await app.SeedUserAsync();
        using var client = app.Factory.CreateClient();
        var login = await app.LoginAsync(client);

        var pair = (await (await AuthTestApp.RefreshAsync(client, login.RefreshToken))
            .Content.ReadFromJsonAsync<LoginResponse>())!;
        AuthTestApp.UseBearer(client, pair.AccessToken);

        var response = await client.PostAsJsonAsync("/api/quotes", NewQuote);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Each_new_refresh_token_can_be_used_once_in_a_chain()
    {
        await using var app = new AuthTestApp(_sqlServer);
        await app.SeedUserAsync();
        using var client = app.Factory.CreateClient();
        var token = (await app.LoginAsync(client)).RefreshToken;

        for (var i = 0; i < 3; i++)
        {
            var response = await AuthTestApp.RefreshAsync(client, token);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            token = (await response.Content.ReadFromJsonAsync<LoginResponse>())!.RefreshToken;
        }
    }

    // ---------- Refresh: refused ----------

    [Fact]
    public async Task Refresh_with_an_unknown_token_returns_401()
    {
        await using var app = new AuthTestApp(_sqlServer);
        using var client = app.Factory.CreateClient();

        var response = await AuthTestApp.RefreshAsync(client, TokenService.CreateRefreshToken());

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains("Please log in again.", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Refresh_with_an_expired_token_returns_401()
    {
        await using var app = new AuthTestApp(_sqlServer);
        await app.SeedUserAsync();
        using var client = app.Factory.CreateClient();
        var expired = await app.AddRefreshTokenRowAsync(expiresAt: DateTimeOffset.UtcNow.AddSeconds(-1));

        var response = await AuthTestApp.RefreshAsync(client, expired);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Refresh_without_a_token_returns_400()
    {
        await using var app = new AuthTestApp(_sqlServer);
        using var client = app.Factory.CreateClient();

        var response = await AuthTestApp.RefreshAsync(client, "");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("refresh_token", await response.Content.ReadAsStringAsync());
    }

    // ---------- Logout ----------

    [Fact]
    public async Task Logout_revokes_the_refresh_token_so_it_cannot_refresh_any_more()
    {
        await using var app = new AuthTestApp(_sqlServer);
        await app.SeedUserAsync();
        using var client = app.Factory.CreateClient();
        var login = await app.LoginAsync(client);

        var logout = await AuthTestApp.LogoutAsync(client, login.RefreshToken);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        var row = await app.FindRefreshTokenRowAsync(login.RefreshToken);
        Assert.NotNull(row!.RevokedAt);
        Assert.Null(row.ReplacedByToken);   // revoked by logout, not replaced

        var refresh = await AuthTestApp.RefreshAsync(client, login.RefreshToken);
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);

        // A logged-out token is NOT a leak, so no security event.
        Assert.DoesNotContain(app.Logs.Entries, e => e.EventId.Id == RefreshTokenService.ReuseDetectedEvent.Id);
    }

    [Fact]
    public async Task Logout_twice_or_with_an_unknown_token_still_returns_204()
    {
        await using var app = new AuthTestApp(_sqlServer);
        await app.SeedUserAsync();
        using var client = app.Factory.CreateClient();
        var login = await app.LoginAsync(client);

        Assert.Equal(HttpStatusCode.NoContent, (await AuthTestApp.LogoutAsync(client, login.RefreshToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await AuthTestApp.LogoutAsync(client, login.RefreshToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await AuthTestApp.LogoutAsync(client, TokenService.CreateRefreshToken())).StatusCode);
    }

    [Fact]
    public async Task Logout_without_a_token_returns_400()
    {
        // Without this check the endpoint would hash a null token and answer 500.
        await using var app = new AuthTestApp(_sqlServer);
        using var client = app.Factory.CreateClient();

        var response = await AuthTestApp.LogoutAsync(client, "");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("refresh_token", await response.Content.ReadAsStringAsync());
    }

    // ---------- Reuse detection ----------

    [Fact]
    public async Task Reusing_a_replaced_token_revokes_the_whole_family_and_logs_a_security_event()
    {
        await using var app = new AuthTestApp(_sqlServer);
        await app.SeedUserAsync();
        using var client = app.Factory.CreateClient();

        // Chain: A (login) -> B -> C. C is the only active token.
        var a = (await app.LoginAsync(client)).RefreshToken;
        var b = (await (await AuthTestApp.RefreshAsync(client, a)).Content.ReadFromJsonAsync<LoginResponse>())!.RefreshToken;
        var c = (await (await AuthTestApp.RefreshAsync(client, b)).Content.ReadFromJsonAsync<LoginResponse>())!.RefreshToken;

        // Someone presents A again: A was already replaced, so it leaked.
        var reuse = await AuthTestApp.RefreshAsync(client, a);
        Assert.Equal(HttpStatusCode.Unauthorized, reuse.StatusCode);

        // The newest token C is now revoked too: everyone must log in again.
        Assert.NotNull((await app.FindRefreshTokenRowAsync(c))!.RevokedAt);
        var refreshWithC = await AuthTestApp.RefreshAsync(client, c);
        Assert.Equal(HttpStatusCode.Unauthorized, refreshWithC.StatusCode);

        // Security event in the log, with the event id and without the token text.
        var securityEvent = Assert.Single(app.Logs.Entries,
            e => e.EventId.Id == RefreshTokenService.ReuseDetectedEvent.Id);
        Assert.Equal(LogLevel.Warning, securityEvent.Level);
        Assert.Contains("reuse detected", securityEvent.Message);
        Assert.Contains("Revoked 1 active token", securityEvent.Message);
        Assert.DoesNotContain(a, securityEvent.Message);

        // Logging in again with the password still works and starts a new family.
        var newLogin = await app.LoginAsync(client);
        Assert.Equal(HttpStatusCode.OK, (await AuthTestApp.RefreshAsync(client, newLogin.RefreshToken)).StatusCode);
    }

    [Fact]
    public async Task Reuse_in_one_family_does_not_touch_another_login()
    {
        await using var app = new AuthTestApp(_sqlServer);
        await app.SeedUserAsync();
        using var client = app.Factory.CreateClient();

        // Same user, two devices: two separate logins, two separate families.
        var laptop = (await app.LoginAsync(client)).RefreshToken;
        var phone = (await app.LoginAsync(client)).RefreshToken;

        // The laptop refreshes, then its old token is reused.
        await AuthTestApp.RefreshAsync(client, laptop);
        await AuthTestApp.RefreshAsync(client, laptop);

        // The phone's family is not affected.
        var phoneRefresh = await AuthTestApp.RefreshAsync(client, phone);
        Assert.Equal(HttpStatusCode.OK, phoneRefresh.StatusCode);
    }
}
