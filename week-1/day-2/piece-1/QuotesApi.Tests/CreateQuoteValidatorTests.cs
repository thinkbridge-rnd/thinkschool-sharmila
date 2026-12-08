using QuotesApi.Contracts;
using QuotesApi.Validation;

namespace QuotesApi.Tests;

public class CreateQuoteValidatorTests
{
    private readonly CreateQuoteValidator _validator = new();

    [Fact]
    public void Valid_request_has_no_errors()
    {
        var errors = _validator.Validate(new CreateQuoteRequest("Donald Knuth", "Premature optimization..."));

        Assert.Empty(errors);
    }

    [Fact]
    public void Empty_author_and_text_give_both_errors()
    {
        var errors = _validator.Validate(new CreateQuoteRequest("  ", null));

        Assert.Equal("Author is required.", Assert.Single(errors["author"]));
        Assert.Equal("Quote text is required.", Assert.Single(errors["text"]));
    }

    [Fact]
    public void Too_long_author_is_rejected()
    {
        var longAuthor = new string('a', CreateQuoteValidator.MaxAuthorLength + 1);

        var errors = _validator.Validate(new CreateQuoteRequest(longAuthor, "Some text"));

        Assert.True(errors.ContainsKey("author"));
        Assert.False(errors.ContainsKey("text"));
    }
}
