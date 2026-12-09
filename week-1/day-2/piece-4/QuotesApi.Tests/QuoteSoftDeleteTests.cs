using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Contracts;
using QuotesApi.Data;

namespace QuotesApi.Tests;

public class QuoteSoftDeleteTests
{
    // Full flow through the real app: create -> delete -> the API can't see it any more,
    // but the row is still in the database with IsDeleted = true.
    [Fact]
    public async Task Deleted_quote_is_hidden_from_the_API_but_kept_in_the_database()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"quotes-softdelete-test-{Guid.NewGuid()}.db");

        try
        {
            await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
                builder.UseSetting("ConnectionStrings:Quotes", $"Data Source={dbPath};Pooling=False"));

            using var client = factory.CreateClient();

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
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
            var row = await db.Quotes.IgnoreQueryFilters().SingleAsync(q => q.Id == created.Id);

            Assert.True(row.IsDeleted);
            Assert.Equal("Premature optimization is the root of all evil.", row.Text);
        }
        finally
        {
            try { File.Delete(dbPath); } catch (IOException) { /* temp file, not important */ }
        }
    }

    [Fact]
    public async Task Creating_a_quote_with_text_over_1000_characters_returns_400()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"quotes-create-test-{Guid.NewGuid()}.db");

        try
        {
            await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
                builder.UseSetting("ConnectionStrings:Quotes", $"Data Source={dbPath};Pooling=False"));

            using var client = factory.CreateClient();

            var response = await client.PostAsJsonAsync("/api/quotes",
                new CreateQuoteRequest("Knuth", new string('a', 1001)));

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains("between 1 and 1000", await response.Content.ReadAsStringAsync());
        }
        finally
        {
            try { File.Delete(dbPath); } catch (IOException) { /* temp file, not important */ }
        }
    }
}
