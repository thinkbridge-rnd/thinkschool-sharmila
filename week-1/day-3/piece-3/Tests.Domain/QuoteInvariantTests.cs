using FluentAssertions;
using QuotesApi.Models;

namespace Tests.Domain;

/// <summary>
/// One test per rule (invariant) of the rich Quote model.
/// Pure C#: no database, no web server. Quote.Create returns a Result instead of
/// throwing, so the tests check result.IsSuccess / result.Error.
/// </summary>
public class QuoteInvariantTests
{
    private const string Owner = "local:1";

    [Fact]
    public void Valid_author_and_text_create_a_quote_with_trimmed_values()
    {
        var result = Quote.Create("  Donald Knuth  ", "  Premature optimization is the root of all evil.  ", Owner);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Author.Should().Be("Donald Knuth");
        result.Value.Text.Should().Be("Premature optimization is the root of all evil.");
        result.Value.IsDeleted.Should().BeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Empty_text_is_rejected(string? text)
    {
        var result = Quote.Create("Knuth", text, Owner);

        result.IsSuccess.Should().BeFalse();
        result.Error!.Field.Should().Be("text");
    }

    [Fact]
    public void Text_of_exactly_1000_characters_is_allowed()
    {
        Quote.Create("Knuth", new string('a', 1000), Owner).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void Text_of_1001_characters_is_rejected()
    {
        var result = Quote.Create("Knuth", new string('a', 1001), Owner);

        result.IsSuccess.Should().BeFalse();
        result.Error!.Field.Should().Be("text");
        result.Error.Message.Should().Contain("between 1 and 1000");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Empty_author_is_rejected(string? author)
    {
        var result = Quote.Create(author, "Some text", Owner);

        result.IsSuccess.Should().BeFalse();
        result.Error!.Field.Should().Be("author");
    }

    [Fact]
    public void Author_of_exactly_200_characters_is_allowed()
    {
        Quote.Create(new string('a', 200), "Some text", Owner).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void Author_of_201_characters_is_rejected()
    {
        var result = Quote.Create(new string('a', 201), "Some text", Owner);

        result.IsSuccess.Should().BeFalse();
        result.Error!.Field.Should().Be("author");
        result.Error.Message.Should().Contain("between 1 and 200");
    }

    [Fact]
    public void Delete_sets_the_flag_and_keeps_the_text()
    {
        var quote = Quote.Create("Knuth", "Some text", Owner).Value!;

        quote.Delete();

        quote.IsDeleted.Should().BeTrue();
        quote.Text.Should().Be("Some text");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Quote_without_an_owner_is_rejected(string? ownerId)
    {
        var result = Quote.Create("Knuth", "Some text", ownerId);

        result.IsSuccess.Should().BeFalse();
        result.Error!.Field.Should().Be("ownerId");
    }

    [Fact]
    public void Only_the_exact_owner_owns_the_quote()
    {
        var quote = Quote.Create("Knuth", "Some text", "local:1").Value!;

        quote.IsOwnedBy("local:1").Should().BeTrue();
        quote.IsOwnedBy("local:2").Should().BeFalse();
        quote.IsOwnedBy("local:10").Should().BeFalse();
        quote.IsOwnedBy("LOCAL:1").Should().BeFalse();
    }

    [Fact]
    public void Text_cannot_be_changed_from_outside_the_class()
    {
        // "quote.Text = ..." would not even compile. This test keeps it that way:
        // if someone makes the setter public again, this test fails.
        var setter = typeof(Quote).GetProperty(nameof(Quote.Text))!.SetMethod;

        setter!.IsPublic.Should().BeFalse();
    }
}
