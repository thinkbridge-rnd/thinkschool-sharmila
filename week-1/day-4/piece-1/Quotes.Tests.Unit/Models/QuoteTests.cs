using FluentAssertions;
using QuotesApi.Models;

namespace Quotes.Tests.Unit.Models;

/// <summary>
/// Unit tests for Quote: the Quote.Create factory (success and every failure),
/// IsOwnedBy and Delete. Pure C#: no database, no web server.
/// </summary>
public class QuoteTests
{
    // ---------- Create: success ----------

    [Fact]
    public void Create_ValidInput_ReturnsQuoteWithTrimmedValues()
    {
        // Arrange
        var author = "  Donald Knuth  ";
        var text = "  Premature optimization is the root of all evil.  ";
        var ownerId = "local:1";

        // Act
        var result = Quote.Create(author, text, ownerId);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Error.Should().BeNull();
        result.Value!.Author.Should().Be("Donald Knuth");
        result.Value.Text.Should().Be("Premature optimization is the root of all evil.");
        result.Value.OwnerId.Should().Be("local:1");
        result.Value.IsDeleted.Should().BeFalse();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(200)]
    public void Create_AuthorAtLengthLimit_ReturnsSuccess(int authorLength)
    {
        // Arrange
        var author = new string('a', authorLength);

        // Act
        var result = Quote.Create(author, "Some text", "local:1");

        // Assert
        result.IsSuccess.Should().BeTrue();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1000)]
    public void Create_TextAtLengthLimit_ReturnsSuccess(int textLength)
    {
        // Arrange
        var text = new string('a', textLength);

        // Act
        var result = Quote.Create("Knuth", text, "local:1");

        // Assert
        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void Create_AuthorOf200CharsWithSurroundingSpaces_ReturnsSuccess()
    {
        // Arrange: 204 characters in total, but only 200 after trimming.
        var author = "  " + new string('a', 200) + "  ";

        // Act
        var result = Quote.Create(author, "Some text", "local:1");

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value!.Author.Should().HaveLength(200);
    }

    [Fact]
    public void Create_OwnerIdOf100Chars_ReturnsSuccess()
    {
        // Arrange
        var ownerId = new string('o', 100);

        // Act
        var result = Quote.Create("Knuth", "Some text", ownerId);

        // Assert
        result.IsSuccess.Should().BeTrue();
    }

    // ---------- Create: every failure mode ----------

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_BlankAuthor_ReturnsAuthorError(string? author)
    {
        // Arrange
        var expected = new DomainError("author", "Author must be between 1 and 200 characters.");

        // Act
        var result = Quote.Create(author, "Some text", "local:1");

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.Value.Should().BeNull();
        result.Error.Should().Be(expected);
    }

    [Fact]
    public void Create_AuthorOf201Chars_ReturnsAuthorError()
    {
        // Arrange
        var author = new string('a', 201);
        var expected = new DomainError("author", "Author must be between 1 and 200 characters.");

        // Act
        var result = Quote.Create(author, "Some text", "local:1");

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Be(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_BlankText_ReturnsTextError(string? text)
    {
        // Arrange
        var expected = new DomainError("text", "Quote text must be between 1 and 1000 characters.");

        // Act
        var result = Quote.Create("Knuth", text, "local:1");

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.Value.Should().BeNull();
        result.Error.Should().Be(expected);
    }

    [Fact]
    public void Create_TextOf1001Chars_ReturnsTextError()
    {
        // Arrange
        var text = new string('a', 1001);
        var expected = new DomainError("text", "Quote text must be between 1 and 1000 characters.");

        // Act
        var result = Quote.Create("Knuth", text, "local:1");

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Be(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_BlankOwnerId_ReturnsOwnerIdError(string? ownerId)
    {
        // Arrange
        var expected = new DomainError("ownerId", "A quote must have an owner.");

        // Act
        var result = Quote.Create("Knuth", "Some text", ownerId);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.Value.Should().BeNull();
        result.Error.Should().Be(expected);
    }

    [Fact]
    public void Create_OwnerIdOf101Chars_ReturnsOwnerIdError()
    {
        // Arrange
        var ownerId = new string('o', 101);
        var expected = new DomainError("ownerId", "A quote must have an owner.");

        // Act
        var result = Quote.Create("Knuth", "Some text", ownerId);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Be(expected);
    }

    [Fact]
    public void Create_AuthorAndTextBothInvalid_ReturnsAuthorErrorFirst()
    {
        // Arrange: author is checked first, so its error is the one returned.
        string? author = "";
        string? text = "";

        // Act
        var result = Quote.Create(author, text, "local:1");

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.Error!.Field.Should().Be("author");
    }

    // ---------- Text and Author cannot change ----------

    [Theory]
    [InlineData(nameof(Quote.Text))]
    [InlineData(nameof(Quote.Author))]
    public void Setter_TextOrAuthor_IsNotPublic(string propertyName)
    {
        // Arrange
        var property = typeof(Quote).GetProperty(propertyName)!;

        // Act
        var setter = property.SetMethod;

        // Assert: "quote.Text = ..." must never compile from outside the class.
        setter.Should().NotBeNull();
        setter!.IsPublic.Should().BeFalse();
    }

    // ---------- IsOwnedBy ----------

    [Fact]
    public void IsOwnedBy_SameUserKey_ReturnsTrue()
    {
        // Arrange
        var quote = Quote.Create("Knuth", "Some text", "local:1").Value!;

        // Act
        var isOwner = quote.IsOwnedBy("local:1");

        // Assert
        isOwner.Should().BeTrue();
    }

    [Theory]
    [InlineData("local:2")]
    [InlineData("local:10")]
    [InlineData("LOCAL:1")]
    [InlineData("entra:1")]
    [InlineData("")]
    public void IsOwnedBy_DifferentUserKey_ReturnsFalse(string userKey)
    {
        // Arrange
        var quote = Quote.Create("Knuth", "Some text", "local:1").Value!;

        // Act
        var isOwner = quote.IsOwnedBy(userKey);

        // Assert
        isOwner.Should().BeFalse();
    }

    // ---------- Delete ----------

    [Fact]
    public void Delete_ActiveQuote_SetsIsDeletedAndKeepsText()
    {
        // Arrange
        var quote = Quote.Create("Knuth", "Some text", "local:1").Value!;

        // Act
        quote.Delete();

        // Assert
        quote.IsDeleted.Should().BeTrue();
        quote.Text.Should().Be("Some text");
    }

    [Fact]
public void Deliberately_failing_test_to_check_ci_blocks_merge()
{
    Assert.Equal(1, 2);
}

    [Fact]
    public void Delete_AlreadyDeletedQuote_StaysDeleted()
    {
        // Arrange
        var quote = Quote.Create("Knuth", "Some text", "local:1").Value!;
        quote.Delete();

        // Act
        quote.Delete();

        // Assert
        quote.IsDeleted.Should().BeTrue();
    }
}
