using Quotes.Tests.Integration.Infrastructure;
using QuotesApi.Contracts;
using QuotesApi.Features.Quotes.Queries;

namespace Quotes.Tests.Integration.Tests;

/// <summary>
/// GET /api/quotes/dapper must return EXACTLY what the EF Core version (GET /api/quotes) returns.
/// The data includes a soft-deleted quote and a quote in collections, because those are the
/// two things the hand-written SQL has to get right by itself (EF Core does them for us).
/// </summary>
[Collection(SqlServerCollection.Name)]
public class QuoteDapperTests : IntegrationTestBase
{
    public QuoteDapperTests(SqlServerFixture sqlServer) : base(sqlServer) { }

    [Fact]
    public async Task GetQuotesWithDapper_ReturnsTheSamePageAsEfCore()
    {
        // Arrange: three quotes; one is in two collections, one is soft-deleted.
        await SignInAsync(Client, OwnerEmail);
        var inCollections = await CreateQuoteAsync(Client, text: "In two collections");
        await CreateQuoteAsync(Client, text: "In no collection");
        var deleted = await CreateQuoteAsync(Client, text: "Deleted");
        var morning = await CreateCollectionAsync(Client, "Morning motivation");
        var evening = await CreateCollectionAsync(Client, "Evening thoughts");
        await AddToCollectionAsync(morning.Id, inCollections.Id);
        await AddToCollectionAsync(evening.Id, inCollections.Id);
        (await Client.DeleteAsync($"/api/quotes/{deleted.Id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        // Act
        var ef = await Client.GetFromJsonAsync<PagedResult<QuoteListItem>>("/api/quotes");
        var dapper = await Client.GetFromJsonAsync<PagedResult<QuoteListItem>>("/api/quotes/dapper");

        // Assert: same rows, same order, same counts, and the deleted quote is in neither.
        dapper!.TotalCount.Should().Be(2);
        dapper.Items.Should().Equal(ef!.Items);
        dapper.Items.Should().NotContain(q => q.Id == deleted.Id);
        dapper.Items.Single(q => q.Id == inCollections.Id).SavedInCollections.Should().Be(2);
    }

    [Fact]
    public async Task GetQuotesWithDapper_SecondPage_ReturnsOnlyTheQuotesOnThatPage()
    {
        // Arrange: three quotes, two per page -> page 2 holds only the third one.
        await SignInAsync(Client, OwnerEmail);
        await CreateQuoteAsync(Client, text: "First");
        await CreateQuoteAsync(Client, text: "Second");
        var third = await CreateQuoteAsync(Client, text: "Third");

        // Act
        var page = await Client.GetFromJsonAsync<PagedResult<QuoteListItem>>("/api/quotes/dapper?page=2&size=2");

        // Assert
        page!.TotalCount.Should().Be(3);
        page.Page.Should().Be(2);
        page.Items.Should().ContainSingle().Which.Id.Should().Be(third.Id);
    }

    [Fact]
    public async Task GetQuotesWithDapper_InvalidPaging_Returns400ValidationProblem()
    {
        // Act
        var response = await Client.GetAsync("/api/quotes/dapper?page=0&size=500");

        // Assert: the same paging rules as the EF Core endpoint.
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadProblemAsync(response)).Errors.Should().ContainKeys("page", "size");
    }

    private async Task AddToCollectionAsync(int collectionId, int quoteId)
    {
        var response = await Client.PostAsync($"/api/collections/{collectionId}/quotes/{quoteId}", content: null);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
