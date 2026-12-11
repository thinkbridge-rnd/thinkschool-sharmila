using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using QuotesApi.Auth;
using QuotesApi.Contracts;

namespace QuotesApi.Tests;

/// <summary>
/// Day 3 piece 3: the collections endpoints that CHANGE data now need the
/// can-edit-collections policy (signed in + quotes.write scope).
/// 401 = no token or a bad token. 403 = valid token, but no quotes.write.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class CollectionAuthorizationTests
{
    private readonly SqlServerFixture _sqlServer;

    public CollectionAuthorizationTests(SqlServerFixture sqlServer)
    {
        _sqlServer = sqlServer;
    }

    private static readonly CreateCollectionRequest NewCollection = new("Favourites", "owner-1");

    private static readonly CreateQuoteRequest NewQuote =
        new("Grace Hopper", "The most dangerous phrase is: we've always done it this way.");

    private static EntraOptions EntraOf(AuthTestApp app) =>
        app.Factory.Services.GetRequiredService<IOptions<EntraOptions>>().Value;

    /// <summary>Creates a collection with a write token and returns its id.</summary>
    private static async Task<int> CreateCollectionAsync(AuthTestApp app, HttpClient client)
    {
        AuthTestApp.UseBearer(client, app.CreateToken(scopes: QuoteScopes.Write));
        var response = await client.PostAsJsonAsync("/api/collections", NewCollection);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CollectionResponse>())!.Id;
    }

    /// <summary>Creates a quote with a write token and returns its id.</summary>
    private static async Task<int> CreateQuoteAsync(AuthTestApp app, HttpClient client)
    {
        AuthTestApp.UseBearer(client, app.CreateToken(scopes: QuoteScopes.Write));
        var response = await client.PostAsJsonAsync("/api/quotes", NewQuote);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<QuoteResponse>())!.Id;
    }

    // ---------- POST /api/collections ----------

    [Fact]
    public async Task Create_collection_without_a_token_returns_401()
    {
        await using var app = new AuthTestApp(_sqlServer);
        using var client = app.Factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/collections", NewCollection);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Create_collection_with_an_expired_token_returns_401()
    {
        await using var app = new AuthTestApp(_sqlServer);
        using var client = app.Factory.CreateClient();

        // Issued an hour ago with a 15-minute lifetime: already expired.
        AuthTestApp.UseBearer(client, app.CreateTokenAt(DateTimeOffset.UtcNow.AddHours(-1)));

        var response = await client.PostAsJsonAsync("/api/collections", NewCollection);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Create_collection_with_only_quotes_read_returns_403()
    {
        await using var app = new AuthTestApp(_sqlServer);
        using var client = app.Factory.CreateClient();
        AuthTestApp.UseBearer(client, app.CreateToken(scopes: QuoteScopes.Read));

        var response = await client.PostAsJsonAsync("/api/collections", NewCollection);

        // The token is valid (authentication passed), the policy said no: 403, not 401.
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Create_collection_with_quotes_write_returns_201()
    {
        await using var app = new AuthTestApp(_sqlServer);
        using var client = app.Factory.CreateClient();
        AuthTestApp.UseBearer(client, app.CreateToken(scopes: QuoteScopes.Write));

        var response = await client.PostAsJsonAsync("/api/collections", NewCollection);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Entra_token_with_quotes_write_can_create_a_collection_and_read_only_gets_403()
    {
        using var entra = new FakeEntra();
        await using var app = new AuthTestApp(_sqlServer, entra.UseIn);
        using var client = app.Factory.CreateClient();

        AuthTestApp.UseBearer(client, entra.CreateToken(EntraOf(app), scopes: QuoteScopes.Read));
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.PostAsJsonAsync("/api/collections", NewCollection)).StatusCode);

        AuthTestApp.UseBearer(client, entra.CreateToken(EntraOf(app), scopes: "quotes.read quotes.write"));
        Assert.Equal(HttpStatusCode.Created,
            (await client.PostAsJsonAsync("/api/collections", NewCollection)).StatusCode);
    }

    // ---------- POST /api/collections/{id}/quotes/{quoteId} ----------

    [Fact]
    public async Task Add_quote_to_collection_needs_quotes_write_401_403_200()
    {
        await using var app = new AuthTestApp(_sqlServer);
        using var client = app.Factory.CreateClient();
        var collectionId = await CreateCollectionAsync(app, client);
        var quoteId = await CreateQuoteAsync(app, client);
        var url = $"/api/collections/{collectionId}/quotes/{quoteId}";

        client.DefaultRequestHeaders.Authorization = null;
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync(url, null)).StatusCode);

        AuthTestApp.UseBearer(client, app.CreateToken(scopes: QuoteScopes.Read));
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync(url, null)).StatusCode);

        AuthTestApp.UseBearer(client, app.CreateToken(scopes: QuoteScopes.Write));
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync(url, null)).StatusCode);
    }

    // ---------- DELETE /api/collections/{id}/quotes/{quoteId} ----------

    [Fact]
    public async Task Remove_quote_from_collection_needs_quotes_write_401_403_204()
    {
        await using var app = new AuthTestApp(_sqlServer);
        using var client = app.Factory.CreateClient();
        var collectionId = await CreateCollectionAsync(app, client);
        var quoteId = await CreateQuoteAsync(app, client);
        var url = $"/api/collections/{collectionId}/quotes/{quoteId}";

        AuthTestApp.UseBearer(client, app.CreateToken(scopes: QuoteScopes.Write));
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync(url, null)).StatusCode);

        client.DefaultRequestHeaders.Authorization = null;
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.DeleteAsync(url)).StatusCode);

        AuthTestApp.UseBearer(client, app.CreateToken(scopes: QuoteScopes.Read));
        Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync(url)).StatusCode);

        // The 401 and 403 calls above must not have removed anything.
        AuthTestApp.UseBearer(client, app.CreateToken(scopes: QuoteScopes.Write));
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(url)).StatusCode);
    }

    // ---------- GET stays open ----------

    [Fact]
    public async Task GET_collection_still_works_without_a_token()
    {
        await using var app = new AuthTestApp(_sqlServer);
        using var client = app.Factory.CreateClient();
        var collectionId = await CreateCollectionAsync(app, client);

        client.DefaultRequestHeaders.Authorization = null;
        var response = await client.GetAsync($"/api/collections/{collectionId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
