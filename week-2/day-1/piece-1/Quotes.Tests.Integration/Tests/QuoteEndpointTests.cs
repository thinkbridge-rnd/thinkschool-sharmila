using System.Net.Http.Headers;
using System.Text;
using Quotes.Tests.Integration.Infrastructure;
using QuotesApi.Contracts;

namespace Quotes.Tests.Integration.Tests;

/// <summary>
/// /api/quotes through the real pipeline.
/// GET is open to everyone; POST and DELETE need a token (and DELETE needs to be the owner).
/// </summary>
[Collection(SqlServerCollection.Name)]
public class QuoteEndpointTests : IntegrationTestBase
{
    public QuoteEndpointTests(SqlServerFixture sqlServer) : base(sqlServer) { }

    // ---------- GET /api/quotes ----------

    [Fact]
    public async Task GetQuotes_EmptyDatabase_Returns200WithEmptyPage()
    {
        // Act
        var response = await Client.GetAsync("/api/quotes");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var page = await response.Content.ReadFromJsonAsync<PagedResult<QuoteResponse>>();
        page!.Items.Should().BeEmpty();
        page.TotalCount.Should().Be(0);
        page.Page.Should().Be(1);
        page.Size.Should().Be(10);
    }

    [Fact]
    public async Task GetQuotes_SecondPage_ReturnsOnlyTheQuotesOnThatPage()
    {
        // Arrange: three quotes, two per page -> page 2 holds only the third one.
        await SignInAsync(Client, OwnerEmail);
        await CreateQuoteAsync(Client, text: "First");
        await CreateQuoteAsync(Client, text: "Second");
        var third = await CreateQuoteAsync(Client, text: "Third");

        // Act
        var response = await Client.GetAsync("/api/quotes?page=2&size=2");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var page = await response.Content.ReadFromJsonAsync<PagedResult<QuoteResponse>>();
        page!.TotalCount.Should().Be(3);
        page.Items.Should().ContainSingle().Which.Should().Be(third);
    }

    [Fact]
    public async Task GetQuotes_InvalidPaging_Returns400ValidationProblem()
    {
        // Act
        var response = await Client.GetAsync("/api/quotes?page=0&size=500");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await ReadProblemAsync(response);
        problem.Status.Should().Be(400);
        problem.Errors.Should().ContainKeys("page", "size");
    }

    // ---------- GET /api/quotes/{id} ----------

    [Fact]
    public async Task GetQuoteById_UnknownId_Returns404ProblemDetails()
    {
        // Act
        var response = await Client.GetAsync("/api/quotes/999");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var problem = await ReadProblemAsync(response);
        problem.Title.Should().Be("Quote not found");
        problem.Detail.Should().Contain("999");
    }

    // ---------- POST /api/quotes ----------

    [Fact]
    public async Task CreateQuote_WithToken_Returns201_AndTheQuoteCanBeReadBack()
    {
        // Arrange
        await SignInAsync(Client, OwnerEmail);

        // Act
        var response = await Client.PostAsJsonAsync(
            "/api/quotes", new CreateQuoteRequest("  Seneca  ", "  We suffer more in imagination than in reality.  "));

        // Assert: 201, a Location header, and the trimmed values in the body...
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await response.Content.ReadFromJsonAsync<QuoteResponse>();
        created!.Author.Should().Be("Seneca");
        created.Text.Should().Be("We suffer more in imagination than in reality.");
        response.Headers.Location!.ToString().Should().Be($"/api/quotes/{created.Id}");

        // ...and it was really saved: a separate GET finds it in the database.
        var read = await Client.GetFromJsonAsync<QuoteResponse>($"/api/quotes/{created.Id}");
        read.Should().Be(created);
    }

    [Fact]
    public async Task CreateQuote_WithoutToken_Returns401()
    {
        // Act: Client has no Authorization header.
        var response = await Client.PostAsJsonAsync("/api/quotes", new CreateQuoteRequest("Seneca", "Some text"));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Headers.WwwAuthenticate.Should().ContainSingle().Which.Scheme.Should().Be("Bearer");
    }

    [Fact]
    public async Task CreateQuote_WithInvalidToken_Returns401()
    {
        // Arrange: a header that looks right but holds no real token.
        Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "not-a-real-token");

        // Act
        var response = await Client.PostAsJsonAsync("/api/quotes", new CreateQuoteRequest("Seneca", "Some text"));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task CreateQuote_EmptyText_Returns400ValidationProblem()
    {
        // Arrange
        await SignInAsync(Client, OwnerEmail);

        // Act
        var response = await Client.PostAsJsonAsync("/api/quotes", new CreateQuoteRequest("Seneca", "   "));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await ReadProblemAsync(response);
        problem.Status.Should().Be(400);
        problem.Errors.Should().ContainKey("text")
            .WhoseValue.Should().ContainSingle()
            .Which.Should().Be("Quote text must be between 1 and 1000 characters.");
    }

    [Fact]
    public async Task CreateQuote_MalformedJson_Returns400()
    {
        // Arrange
        await SignInAsync(Client, OwnerEmail);
        var brokenJson = new StringContent("{ \"author\": \"Seneca\", ", Encoding.UTF8, "application/json");

        // Act
        var response = await Client.PostAsync("/api/quotes", brokenJson);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    // ---------- DELETE /api/quotes/{id} ----------

    [Fact]
    public async Task DeleteQuote_AsOwner_Returns204_AndTheQuoteIsGone()
    {
        // Arrange
        await SignInAsync(Client, OwnerEmail);
        var quote = await CreateQuoteAsync(Client);

        // Act
        var response = await Client.DeleteAsync($"/api/quotes/{quote.Id}");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await Client.GetAsync($"/api/quotes/{quote.Id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task DeleteQuote_WithoutToken_Returns401_AndTheQuoteStays()
    {
        // Arrange: the owner creates the quote with their own client...
        await SignInAsync(Client, OwnerEmail);
        var quote = await CreateQuoteAsync(Client);

        // ...and a second client with no token tries to delete it.
        using var anonymous = Factory.CreateClient();

        // Act
        var response = await anonymous.DeleteAsync($"/api/quotes/{quote.Id}");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await Client.GetAsync($"/api/quotes/{quote.Id}")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task DeleteQuote_AsAnotherUser_Returns403_AndTheQuoteStays()
    {
        // Arrange: the owner creates the quote...
        await SignInAsync(Client, OwnerEmail);
        var quote = await CreateQuoteAsync(Client);

        // ...and a different, signed-in user tries to delete it.
        using var otherClient = Factory.CreateClient();
        await SignInAsync(otherClient, OtherUserEmail);

        // Act
        var response = await otherClient.DeleteAsync($"/api/quotes/{quote.Id}");

        // Assert: 403, not 401. We know WHO they are; they are just not allowed.
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Client.GetAsync($"/api/quotes/{quote.Id}")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task DeleteQuote_UnknownId_Returns404ProblemDetails()
    {
        // Arrange
        await SignInAsync(Client, OwnerEmail);

        // Act
        var response = await Client.DeleteAsync("/api/quotes/999");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ReadProblemAsync(response)).Title.Should().Be("Quote not found");
    }
}
