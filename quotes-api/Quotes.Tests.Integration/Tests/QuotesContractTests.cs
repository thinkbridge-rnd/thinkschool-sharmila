using System.Text.Json;
using Quotes.Tests.Integration.Infrastructure;

namespace Quotes.Tests.Integration.Tests;

/// <summary>
/// Characterization tests: they pin the JSON that GET /api/quotes returns TODAY,
/// because the Angular app is written against exactly this shape.
/// They read the raw JSON instead of a C# class, so a renamed, removed or added field
/// fails the test. If one fails, the Angular types must be checked too.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class QuotesContractTests : IntegrationTestBase
{
    public QuotesContractTests(SqlServerFixture sqlServer) : base(sqlServer) { }

    [Fact]
    public async Task GetQuotes_ReturnsThePinnedJsonShape()
    {
        // Arrange: every test starts with an empty database, so add one quote.
        await SignInAsync(Client, OwnerEmail);
        var created = await CreateQuoteAsync(Client, author: "Seneca", text: "Pinned text");

        // Reading is open to everyone, so call it without a token.
        using var anonymous = Factory.CreateClient();

        // Act
        var response = await anonymous.GetAsync("/api/quotes?page=1&size=10");

        // Assert: status and content type
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/json");

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;

        // Assert: the page around the quotes
        FieldNames(root).Should().BeEquivalentTo("items", "page", "size", "totalCount");
        root.GetProperty("page").GetInt32().Should().Be(1);
        root.GetProperty("size").GetInt32().Should().Be(10);
        root.GetProperty("totalCount").GetInt32().Should().Be(1);
        root.GetProperty("items").GetArrayLength().Should().Be(1);

        // Assert: one quote
        var quote = root.GetProperty("items")[0];
        FieldNames(quote).Should().BeEquivalentTo(
            "id", "author", "text", "createdAt", "savedInCollections");
        quote.GetProperty("id").GetInt32().Should().Be(created.Id);
        quote.GetProperty("author").GetString().Should().Be("Seneca");
        quote.GetProperty("text").GetString().Should().Be("Pinned text");
        quote.GetProperty("createdAt").ValueKind.Should().Be(JsonValueKind.String);
        quote.GetProperty("savedInCollections").GetInt32().Should().Be(0);
    }

    [Fact]
    public async Task GetQuotes_PageZero_ReturnsThePinnedValidationProblem()
    {
        // Act
        var response = await Client.GetAsync("/api/quotes?page=0&size=10");

        // Assert: status and content type
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;

        // Assert: the fields the Angular error interceptor will read.
        // Other fields (such as "type") are not pinned because the UI does not use them.
        root.GetProperty("status").GetInt32().Should().Be(400);
        root.GetProperty("title").GetString().Should().Be("One or more validation errors occurred.");

        // Only "page" is wrong here, so "size" must not be in the errors.
        var errors = root.GetProperty("errors");
        FieldNames(errors).Should().BeEquivalentTo("page");
        errors.GetProperty("page").EnumerateArray().Select(message => message.GetString())
            .Should().Equal("Page must be 1 or greater.");
    }

    /// <summary>The field names of a JSON object, exactly as they are written in the JSON.</summary>
    private static List<string> FieldNames(JsonElement element) =>
        element.EnumerateObject().Select(property => property.Name).ToList();
}
