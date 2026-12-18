using System.Net;
using Quotes.Tests.Integration.Infrastructure;
using QuotesApi.Contracts;

namespace Quotes.Tests.Integration.Tests;

/// <summary>
/// GET /api/authors/summary-slow through the real pipeline.
/// The endpoint is slow on purpose (performance exercise), but its answer must still be correct.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class AuthorEndpointTests : IntegrationTestBase
{
    public AuthorEndpointTests(SqlServerFixture sqlServer) : base(sqlServer) { }

    [Fact]
    public async Task GetSummarySlow_EmptyDatabase_Returns200WithEmptyList()
    {
        // Act: reading is open, so no token is needed.
        var response = await Client.GetAsync("/api/authors/summary-slow");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var summaries = await response.Content.ReadFromJsonAsync<List<AuthorSummaryResponse>>();
        summaries.Should().BeEmpty();
    }

    [Fact]
    public async Task GetSummarySlow_WithQuotes_ReturnsCountPerAuthor()
    {
        // Arrange: two quotes by Seneca, one by Marcus Aurelius.
        await SignInAsync(Client, OwnerEmail);
        await CreateQuoteAsync(Client, author: "Seneca", text: "First Seneca quote");
        await CreateQuoteAsync(Client, author: "Seneca", text: "Second Seneca quote");
        await CreateQuoteAsync(Client, author: "Marcus Aurelius", text: "The only Marcus quote");

        // Act
        var response = await Client.GetAsync("/api/authors/summary-slow");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var summaries = (await response.Content.ReadFromJsonAsync<List<AuthorSummaryResponse>>())!;
        summaries.Should().HaveCount(2);

        var seneca = summaries.Single(s => s.Author == "Seneca");
        seneca.QuoteCount.Should().Be(2);
        seneca.LatestQuote.Should().NotBeNull();

        var marcus = summaries.Single(s => s.Author == "Marcus Aurelius");
        marcus.QuoteCount.Should().Be(1);
        marcus.LatestQuote.Should().Be("The only Marcus quote");
    }
}
