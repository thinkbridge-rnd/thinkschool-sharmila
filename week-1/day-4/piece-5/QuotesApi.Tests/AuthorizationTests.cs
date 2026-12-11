using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using QuotesApi.Auth;
using QuotesApi.Contracts;
using QuotesApi.Data;

namespace QuotesApi.Tests;

/// <summary>
/// Day 3 piece 2: authorization with policies.
/// 401 = we don't know WHO you are (authentication failed).
/// 403 = we know who you are, but you CAN'T do this (a policy said no).
/// </summary>
[Collection(SqlServerCollection.Name)]
public class AuthorizationTests
{
    private readonly SqlServerFixture _sqlServer;

    public AuthorizationTests(SqlServerFixture sqlServer)
    {
        _sqlServer = sqlServer;
    }

    private static readonly CreateQuoteRequest NewQuote =
        new("Edsger Dijkstra", "Simplicity is prerequisite for reliability.");

    private static EntraOptions EntraOf(AuthTestApp app) =>
        app.Factory.Services.GetRequiredService<IOptions<EntraOptions>>().Value;

    /// <summary>Creates a quote with this token and returns its id.</summary>
    private static async Task<int> CreateQuoteAsAsync(HttpClient client, string token)
    {
        AuthTestApp.UseBearer(client, token);
        var response = await client.PostAsJsonAsync("/api/quotes", NewQuote);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<QuoteResponse>())!.Id;
    }

    private static async Task<HttpResponseMessage> DeleteQuoteAsAsync(HttpClient client, string token, int id)
    {
        AuthTestApp.UseBearer(client, token);
        return await client.DeleteAsync($"/api/quotes/{id}");
    }

    // ---------- can-edit-quotes: the quotes.write scope ----------

    [Fact]
    public async Task Local_token_without_quotes_write_cannot_create_a_quote_403()
    {
        await using var app = new AuthTestApp(_sqlServer);
        using var client = app.Factory.CreateClient();
        AuthTestApp.UseBearer(client, app.CreateToken(scopes: QuoteScopes.Read));

        var response = await client.PostAsJsonAsync("/api/quotes", NewQuote);

        // The token is valid (authentication passed), the policy said no: 403, not 401.
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Local_token_with_quotes_write_can_create_a_quote()
    {
        await using var app = new AuthTestApp(_sqlServer);
        using var client = app.Factory.CreateClient();
        AuthTestApp.UseBearer(client, app.CreateToken(scopes: QuoteScopes.Write));

        var response = await client.PostAsJsonAsync("/api/quotes", NewQuote);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Login_token_carries_both_scopes_so_internal_users_can_write()
    {
        await using var app = new AuthTestApp(_sqlServer);
        await app.SeedUserAsync();
        using var client = app.Factory.CreateClient();
        AuthTestApp.UseBearer(client, (await app.LoginAsync(client)).AccessToken);

        var response = await client.PostAsJsonAsync("/api/quotes", NewQuote);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Theory]
    [InlineData("")]                      // no scopes at all
    [InlineData("quotes.writer")]         // starts with "quotes.write" but is another scope
    [InlineData("QUOTES.WRITE")]          // scopes are case-sensitive
    [InlineData("quotes.read,quotes.write")] // comma is not the separator, space is
    public async Task Token_without_the_exact_quotes_write_scope_gets_403(string scopes)
    {
        await using var app = new AuthTestApp(_sqlServer);
        using var client = app.Factory.CreateClient();
        AuthTestApp.UseBearer(client, app.CreateToken(scopes: scopes));

        var response = await client.PostAsJsonAsync("/api/quotes", NewQuote);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Entra_token_with_only_quotes_read_cannot_create_a_quote_403()
    {
        using var entra = new FakeEntra();
        await using var app = new AuthTestApp(_sqlServer, entra.UseIn);
        using var client = app.Factory.CreateClient();
        AuthTestApp.UseBearer(client, entra.CreateToken(EntraOf(app), scopes: QuoteScopes.Read));

        var response = await client.PostAsJsonAsync("/api/quotes", NewQuote);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Entra_token_with_quotes_write_in_scp_can_create_a_quote()
    {
        using var entra = new FakeEntra();
        await using var app = new AuthTestApp(_sqlServer, entra.UseIn);
        using var client = app.Factory.CreateClient();

        // Real Entra shape: the claim is "scp" (not "scope") and holds both scopes in one string.
        AuthTestApp.UseBearer(client, entra.CreateToken(EntraOf(app), scopes: "quotes.read quotes.write"));

        var response = await client.PostAsJsonAsync("/api/quotes", NewQuote);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task No_token_is_still_401_not_403()
    {
        await using var app = new AuthTestApp(_sqlServer);
        using var client = app.Factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/quotes", NewQuote)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.DeleteAsync("/api/quotes/1")).StatusCode);
    }

    // ---------- can-delete-own-quotes: custom requirement + handler ----------

    [Fact]
    public async Task Owner_can_delete_their_own_quote_204()
    {
        await using var app = new AuthTestApp(_sqlServer);
        using var client = app.Factory.CreateClient();
        var userA = app.CreateToken(userId: 1);

        var id = await CreateQuoteAsAsync(client, userA);
        var response = await DeleteQuoteAsAsync(client, userA, id);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task Another_user_cannot_delete_my_quote_403_and_it_is_not_deleted()
    {
        await using var app = new AuthTestApp(_sqlServer);
        using var client = app.Factory.CreateClient();
        var userA = app.CreateToken(userId: 1);
        var userB = app.CreateToken(userId: 2);

        var id = await CreateQuoteAsAsync(client, userA);
        var response = await DeleteQuoteAsAsync(client, userB, id);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        // The 403 happened BEFORE the endpoint ran, so the quote is still there.
        client.DefaultRequestHeaders.Authorization = null;
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/quotes/{id}")).StatusCode);
    }

    [Fact]
    public async Task Owner_without_quotes_write_cannot_delete_even_their_own_quote_403()
    {
        await using var app = new AuthTestApp(_sqlServer);
        using var client = app.Factory.CreateClient();

        var id = await CreateQuoteAsAsync(client, app.CreateToken(userId: 1));
        var response = await DeleteQuoteAsAsync(client, app.CreateToken(userId: 1, scopes: QuoteScopes.Read), id);

        // Owning the quote is not enough: the policy needs the scope AND ownership.
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Deleting_a_quote_that_does_not_exist_is_still_404()
    {
        await using var app = new AuthTestApp(_sqlServer);
        using var client = app.Factory.CreateClient();

        var response = await DeleteQuoteAsAsync(client, app.CreateToken(), 999);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Entra_user_can_delete_own_quote_but_not_another_Entra_users_quote()
    {
        using var entra = new FakeEntra();
        await using var app = new AuthTestApp(_sqlServer, entra.UseIn);
        using var client = app.Factory.CreateClient();
        var aliceOid = Guid.NewGuid().ToString();
        var bobOid = Guid.NewGuid().ToString();

        var id = await CreateQuoteAsAsync(client, entra.CreateToken(EntraOf(app), oid: aliceOid));

        // Bob: valid token, right scope, wrong person.
        Assert.Equal(HttpStatusCode.Forbidden,
            (await DeleteQuoteAsAsync(client, entra.CreateToken(EntraOf(app), oid: bobOid), id)).StatusCode);

        // Alice again, with a NEW token: same oid, so she is still the owner.
        Assert.Equal(HttpStatusCode.NoContent,
            (await DeleteQuoteAsAsync(client, entra.CreateToken(EntraOf(app), oid: aliceOid), id)).StatusCode);
    }

    [Fact]
    public async Task Local_user_cannot_delete_an_Entra_users_quote()
    {
        using var entra = new FakeEntra();
        await using var app = new AuthTestApp(_sqlServer, entra.UseIn);
        using var client = app.Factory.CreateClient();

        var id = await CreateQuoteAsAsync(client, entra.CreateToken(EntraOf(app)));
        var response = await DeleteQuoteAsAsync(client, app.CreateToken(userId: 1), id);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Owner_is_taken_from_the_token_and_saved_with_the_quote()
    {
        await using var app = new AuthTestApp(_sqlServer);
        using var client = app.Factory.CreateClient();

        var id = await CreateQuoteAsAsync(client, app.CreateToken(userId: 7));

        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
        var row = await db.Quotes.AsNoTracking().SingleAsync(q => q.Id == id);
        Assert.Equal("local:7", row.OwnerId);
    }

    [Fact]
    public async Task Owner_handler_is_created_by_DI_with_its_services()
    {
        await using var app = new AuthTestApp(_sqlServer);
        using var scope = app.Factory.Services.CreateScope();

        // Resolving it proves DI can build it with IQuoteRepository and ILogger injected.
        var handlers = scope.ServiceProvider.GetServices<IAuthorizationHandler>();

        Assert.Contains(handlers, h => h is QuoteOwnerHandler);
    }
}
