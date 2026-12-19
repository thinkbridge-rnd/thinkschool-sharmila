using FluentAssertions;
using NSubstitute;
using QuotesApi.Features.Quotes.Commands;
using QuotesApi.Models;
using QuotesApi.Repositories;

namespace Quotes.Tests.Unit.Features;

/// <summary>
/// Unit tests for the WRITE side of quotes (CQRS-lite).
/// The handlers are called directly, without MediatR, a web server or a database.
/// The repository is a fake (NSubstitute), so each test can check what was saved.
/// </summary>
public class QuoteCommandHandlerTests
{
    [Fact]
    public async Task CreateQuote_ValidInput_SavesTheQuote_AndReturnsItTrimmed()
    {
        // Arrange: the fake repository gives back the same quote it was asked to save.
        var quotes = Substitute.For<IQuoteRepository>();
        quotes.AddAsync(Arg.Any<Quote>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<Quote>());
        var handler = new CreateQuoteHandler(quotes);

        // Act
        var result = await handler.Handle(
            new CreateQuoteCommand("  Seneca  ", "  Some text  ", "local:1"), CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value!.Author.Should().Be("Seneca");
        result.Value.Text.Should().Be("Some text");
        await quotes.Received(1).AddAsync(
            Arg.Is<Quote>(q => q.Author == "Seneca" && q.OwnerId == "local:1"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateQuote_EmptyText_ReturnsTheBrokenRule_AndSavesNothing()
    {
        // Arrange
        var quotes = Substitute.For<IQuoteRepository>();
        var handler = new CreateQuoteHandler(quotes);

        // Act
        var result = await handler.Handle(
            new CreateQuoteCommand("Seneca", "   ", "local:1"), CancellationToken.None);

        // Assert: the rule from Quote.Create comes back, and the repository was never called.
        result.IsSuccess.Should().BeFalse();
        result.Error!.Field.Should().Be("text");
        await quotes.DidNotReceive().AddAsync(Arg.Any<Quote>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeleteQuote_ReturnsWhatTheRepositoryReturns(bool deleted)
    {
        // Arrange
        var quotes = Substitute.For<IQuoteRepository>();
        quotes.DeleteAsync(7, Arg.Any<CancellationToken>()).Returns(deleted);
        var handler = new DeleteQuoteHandler(quotes);

        // Act
        var result = await handler.Handle(new DeleteQuoteCommand(7), CancellationToken.None);

        // Assert
        result.Should().Be(deleted);
    }
}
