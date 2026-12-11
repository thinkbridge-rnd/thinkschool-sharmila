using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Contracts;
using QuotesApi.Data;

namespace QuotesApi.Tests;

[Collection(SqlServerCollection.Name)]
public class QuoteSoftDeleteTests
{
    private readonly SqlServerFixture _sqlServer;

    public QuoteSoftDeleteTests(SqlServerFixture sqlServer)
    {
        _sqlServer = sqlServer;
    }

    // Full flow through the real app: create -> delete -> the API can't see it any more,
    // but the row is still in the database with IsDeleted = true.
    [Fact]
    public async Task Deleted_quote_is_hidden_from_the_API_but_kept_in_the_database()
    {
        await using var app = new AuthTestApp(_sqlServer);
        await app.SeedUserAsync();
        using var client = app.Factory.CreateClient();

        // POST and DELETE need a token since Piece 6.
        AuthTestApp.UseBearer(client, (await app.LoginAsync(client)).AccessToken);

        var createResponse = await client.PostAsJsonAsync("/api/quotes",
            new CreateQuoteRequest("Donald Knuth", "Premature optimization is the root of all evil."));
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var created = await createResponse.Content.ReadFromJsonAsync<QuoteResponse>();

        var deleteResponse = await client.DeleteAsync($"/api/quotes/{created!.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);

        // The API behaves as if it is gone...
        var getResponse = await client.GetAsync($"/api/quotes/{created.Id}");
        Assert.Equal(HttpStatusCode.NotFound, getResponse.StatusCode);

        var secondDelete = await client.DeleteAsync($"/api/quotes/{created.Id}");
        Assert.Equal(HttpStatusCode.NotFound, secondDelete.StatusCode);

        // ...but the row is still there, only flagged.
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
        var row = await db.Quotes.IgnoreQueryFilters().SingleAsync(q => q.Id == created.Id);

        Assert.True(row.IsDeleted);
        Assert.Equal("Premature optimization is the root of all evil.", row.Text);
    }

    [Fact]
    public async Task Creating_a_quote_with_text_over_1000_characters_returns_400()
    {
        await using var app = new AuthTestApp(_sqlServer);
        await app.SeedUserAsync();
        using var client = app.Factory.CreateClient();
        AuthTestApp.UseBearer(client, (await app.LoginAsync(client)).AccessToken);

        var response = await client.PostAsJsonAsync("/api/quotes",
            new CreateQuoteRequest("Knuth", new string('a', 1001)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("between 1 and 1000", await response.Content.ReadAsStringAsync());
    }
}
