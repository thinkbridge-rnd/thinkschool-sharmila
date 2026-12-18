using Quotes.Tests.Integration.Infrastructure;
using QuotesApi.Contracts;

namespace Quotes.Tests.Integration.Tests;

/// <summary>
/// /api/collections through the real pipeline.
/// GET is open to everyone; creating a collection and adding/removing quotes need a token.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class CollectionEndpointTests : IntegrationTestBase
{
    public CollectionEndpointTests(SqlServerFixture sqlServer) : base(sqlServer) { }

    // ---------- POST /api/collections ----------

    [Fact]
    public async Task CreateCollection_WithToken_Returns201_AndTheCollectionCanBeReadBack()
    {
        // Arrange
        await SignInAsync(Client, OwnerEmail);

        // Act
        var response = await Client.PostAsJsonAsync(
            "/api/collections", new CreateCollectionRequest("Morning motivation", "sharmila"));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await response.Content.ReadFromJsonAsync<CollectionResponse>();
        created!.Name.Should().Be("Morning motivation");
        created.Items.Should().BeEmpty();
        response.Headers.Location!.ToString().Should().Be($"/api/collections/{created.Id}");

        var read = await Client.GetFromJsonAsync<CollectionResponse>($"/api/collections/{created.Id}");
        read!.Name.Should().Be("Morning motivation");
    }

    [Fact]
    public async Task CreateCollection_WithoutToken_Returns401()
    {
        // Act
        var response = await Client.PostAsJsonAsync(
            "/api/collections", new CreateCollectionRequest("Morning motivation", "sharmila"));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task CreateCollection_NameTooShort_Returns400ProblemDetails()
    {
        // Arrange
        await SignInAsync(Client, OwnerEmail);

        // Act: names must be 3-80 characters. The Collection constructor throws a
        // DomainException and ExceptionHandlingMiddleware turns it into 400 ProblemDetails.
        var response = await Client.PostAsJsonAsync("/api/collections", new CreateCollectionRequest("ab", "sharmila"));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await ReadProblemAsync(response);
        problem.Status.Should().Be(400);
        problem.Title.Should().Be("A business rule was violated.");
        problem.Detail.Should().Contain("between 3 and 80 characters");
    }

    // ---------- GET /api/collections/{id} ----------

    [Fact]
    public async Task GetCollection_UnknownId_Returns404ProblemDetails()
    {
        // Act
        var response = await Client.GetAsync("/api/collections/999");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ReadProblemAsync(response)).Title.Should().Be("Collection not found");
    }

    // ---------- GET /api/collections/{id}/quotes ----------

    [Fact]
    public async Task GetCollectionQuotes_ReturnsTheFullQuotes_InTheOrderTheyWereAdded()
    {
        // Arrange: two quotes added a minute apart (fake clock), so the order is fixed.
        await SignInAsync(Client, OwnerEmail);
        var first = await CreateQuoteAsync(Client, "Seneca", "First quote");
        var second = await CreateQuoteAsync(Client, "Marcus Aurelius", "Second quote");
        var collection = await CreateCollectionAsync(Client);
        await Client.PostAsync($"/api/collections/{collection.Id}/quotes/{first.Id}", content: null);
        Factory.Clock.Advance(TimeSpan.FromMinutes(1));
        await Client.PostAsync($"/api/collections/{collection.Id}/quotes/{second.Id}", content: null);

        // Act
        var quotes = await Client.GetFromJsonAsync<List<QuoteResponse>>($"/api/collections/{collection.Id}/quotes");

        // Assert
        quotes.Should().Equal(first, second);
    }

    [Fact]
    public async Task GetCollectionQuotes_UnknownId_Returns404ProblemDetails()
    {
        // Act
        var response = await Client.GetAsync("/api/collections/999/quotes");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ReadProblemAsync(response)).Title.Should().Be("Collection not found");
    }

    // ---------- POST /api/collections/{id}/quotes/{quoteId} ----------

    [Fact]
    public async Task AddQuote_Returns200_AndAddedAtComesFromTheFakeClock()
    {
        // Arrange
        await SignInAsync(Client, OwnerEmail);
        var quote = await CreateQuoteAsync(Client);
        var collection = await CreateCollectionAsync(Client);
        var expectedTime = Factory.Clock.UtcNow.UtcDateTime;

        // Act
        var response = await Client.PostAsync($"/api/collections/{collection.Id}/quotes/{quote.Id}", content: null);

        // Assert: the exact time of our fake clock. With the real SystemClock this
        // assertion could never be written, because the time would differ on every run.
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<CollectionResponse>();
        var item = body!.Items.Should().ContainSingle().Subject;
        item.QuoteId.Should().Be(quote.Id);
        item.AddedAt.Should().Be(expectedTime);

        // The item was saved: reading the collection again (from the database) gives the same time.
        var read = await Client.GetFromJsonAsync<CollectionResponse>($"/api/collections/{collection.Id}");
        read!.Items.Should().ContainSingle().Which.AddedAt.Should().Be(expectedTime);
    }

    [Fact]
    public async Task AddQuote_SameQuoteTwice_Returns400ProblemDetails()
    {
        // Arrange
        await SignInAsync(Client, OwnerEmail);
        var quote = await CreateQuoteAsync(Client);
        var collection = await CreateCollectionAsync(Client);
        var url = $"/api/collections/{collection.Id}/quotes/{quote.Id}";
        (await Client.PostAsync(url, content: null)).StatusCode.Should().Be(HttpStatusCode.OK);

        // Act
        var response = await Client.PostAsync(url, content: null);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadProblemAsync(response)).Detail.Should().Contain("already in this collection");
    }

    [Fact]
    public async Task AddQuote_UnknownQuote_Returns404ProblemDetails()
    {
        // Arrange
        await SignInAsync(Client, OwnerEmail);
        var collection = await CreateCollectionAsync(Client);

        // Act
        var response = await Client.PostAsync($"/api/collections/{collection.Id}/quotes/999", content: null);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ReadProblemAsync(response)).Title.Should().Be("Quote not found");
    }

    [Fact]
    public async Task AddQuote_WithoutToken_Returns401()
    {
        // Arrange: set up with a signed-in client, then call with a client that has no token.
        await SignInAsync(Client, OwnerEmail);
        var quote = await CreateQuoteAsync(Client);
        var collection = await CreateCollectionAsync(Client);
        using var anonymous = Factory.CreateClient();

        // Act
        var response = await anonymous.PostAsync($"/api/collections/{collection.Id}/quotes/{quote.Id}", content: null);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // ---------- DELETE /api/collections/{id}/quotes/{quoteId} ----------

    [Fact]
    public async Task RemoveQuote_InCollection_Returns204_AndTheCollectionIsEmpty()
    {
        // Arrange
        await SignInAsync(Client, OwnerEmail);
        var quote = await CreateQuoteAsync(Client);
        var collection = await CreateCollectionAsync(Client);
        await Client.PostAsync($"/api/collections/{collection.Id}/quotes/{quote.Id}", content: null);

        // Act
        var response = await Client.DeleteAsync($"/api/collections/{collection.Id}/quotes/{quote.Id}");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var read = await Client.GetFromJsonAsync<CollectionResponse>($"/api/collections/{collection.Id}");
        read!.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task RemoveQuote_NotInCollection_Returns404ProblemDetails()
    {
        // Arrange
        await SignInAsync(Client, OwnerEmail);
        var quote = await CreateQuoteAsync(Client);
        var collection = await CreateCollectionAsync(Client);

        // Act
        var response = await Client.DeleteAsync($"/api/collections/{collection.Id}/quotes/{quote.Id}");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ReadProblemAsync(response)).Title.Should().Be("Quote not in collection");
    }

    [Fact]
    public async Task RemoveQuote_WithoutToken_Returns401()
    {
        // Arrange
        await SignInAsync(Client, OwnerEmail);
        var quote = await CreateQuoteAsync(Client);
        var collection = await CreateCollectionAsync(Client);
        await Client.PostAsync($"/api/collections/{collection.Id}/quotes/{quote.Id}", content: null);
        using var anonymous = Factory.CreateClient();

        // Act
        var response = await anonymous.DeleteAsync($"/api/collections/{collection.Id}/quotes/{quote.Id}");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
