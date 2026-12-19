using Quotes.Tests.Integration.Infrastructure;
using QuotesApi.Contracts;
using QuotesApi.Features.Quotes.Queries;

namespace Quotes.Tests.Integration.Tests;

/// <summary>
/// The READ models of /api/quotes (CQRS-lite), through the real pipeline and real SQL Server.
/// They check the values that come from ANOTHER table (collections), which the
/// write model (Quote) does not have.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class QuoteReadModelTests : IntegrationTestBase
{
    public QuoteReadModelTests(SqlServerFixture sqlServer) : base(sqlServer) { }

    [Fact]
    public async Task GetQuotes_ShowsInHowManyCollectionsEachQuoteIsSaved()
    {
        // Arrange: quote A is in two collections, quote B in none.
        await SignInAsync(Client, OwnerEmail);
        var quoteA = await CreateQuoteAsync(Client, text: "Quote A");
        var quoteB = await CreateQuoteAsync(Client, text: "Quote B");
        var morning = await CreateCollectionAsync(Client, "Morning motivation");
        var evening = await CreateCollectionAsync(Client, "Evening thoughts");
        await AddToCollectionAsync(morning.Id, quoteA.Id);
        await AddToCollectionAsync(evening.Id, quoteA.Id);

        // Act
        var page = await Client.GetFromJsonAsync<PagedResult<QuoteListItem>>("/api/quotes");

        // Assert
        page!.TotalCount.Should().Be(2);
        page.Items.Single(q => q.Id == quoteA.Id).SavedInCollections.Should().Be(2);
        page.Items.Single(q => q.Id == quoteB.Id).SavedInCollections.Should().Be(0);
    }

    [Fact]
    public async Task GetQuoteById_ShowsTheNamesOfTheCollectionsThatHoldIt()
    {
        // Arrange
        await SignInAsync(Client, OwnerEmail);
        var quote = await CreateQuoteAsync(Client, "Seneca", "Some text");
        var morning = await CreateCollectionAsync(Client, "Morning motivation");
        var evening = await CreateCollectionAsync(Client, "Evening thoughts");
        await AddToCollectionAsync(morning.Id, quote.Id);
        await AddToCollectionAsync(evening.Id, quote.Id);

        // Act
        var details = await Client.GetFromJsonAsync<QuoteDetails>($"/api/quotes/{quote.Id}");

        // Assert: the quote's own values, plus the collection names A to Z.
        details!.Id.Should().Be(quote.Id);
        details.Author.Should().Be("Seneca");
        details.Text.Should().Be("Some text");
        details.Collections.Should().Equal("Evening thoughts", "Morning motivation");
    }

    [Fact]
    public async Task GetQuoteById_QuoteInNoCollection_ReturnsAnEmptyList()
    {
        // Arrange
        await SignInAsync(Client, OwnerEmail);
        var quote = await CreateQuoteAsync(Client);

        // Act
        var details = await Client.GetFromJsonAsync<QuoteDetails>($"/api/quotes/{quote.Id}");

        // Assert
        details!.Collections.Should().BeEmpty();
    }

    private async Task AddToCollectionAsync(int collectionId, int quoteId)
    {
        var response = await Client.PostAsync($"/api/collections/{collectionId}/quotes/{quoteId}", content: null);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
