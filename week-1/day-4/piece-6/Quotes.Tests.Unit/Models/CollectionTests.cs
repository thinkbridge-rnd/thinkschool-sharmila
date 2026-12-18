using FluentAssertions;
using NSubstitute;
using QuotesApi.Models;
using QuotesApi.Time;

namespace Quotes.Tests.Unit.Models;

/// <summary>
/// Unit tests for the Collection aggregate: the name and owner rules in the constructor,
/// and the AddItem / Contains / RemoveItem rules. AddItem takes an IClock, so the tests
/// give it a fake clock (made with NSubstitute) that returns a time we choose.
/// </summary>
public class CollectionTests
{
    // ---------- Constructor ----------

    [Fact]
    public void Constructor_ValidNameAndOwner_StoresTrimmedValues()
    {
        // Arrange
        var name = "  Morning motivation  ";
        var ownerId = "  local:1  ";

        // Act
        var collection = new Collection(name, ownerId);

        // Assert
        collection.Name.Should().Be("Morning motivation");
        collection.OwnerId.Should().Be("local:1");
        collection.Items.Should().BeEmpty();
    }

    [Theory]
    [InlineData(3)]
    [InlineData(80)]
    public void Constructor_NameAtLengthLimit_CreatesCollection(int nameLength)
    {
        // Arrange
        var name = new string('n', nameLength);

        // Act
        var collection = new Collection(name, "local:1");

        // Assert
        collection.Name.Should().HaveLength(nameLength);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ab")]
    [InlineData("   ab   ")]
    public void Constructor_NameShorterThan3AfterTrimming_ThrowsDomainException(string? name)
    {
        // Arrange
        var act = () => new Collection(name, "local:1");

        // Act + Assert (FluentAssertions runs the action and checks that it throws)
        act.Should().Throw<DomainException>()
            .WithMessage("Collection name must be between 3 and 80 characters*");
    }

    [Fact]
    public void Constructor_NameOf81Chars_ThrowsDomainException()
    {
        // Arrange
        var name = new string('n', 81);
        var act = () => new Collection(name, "local:1");

        // Act + Assert
        act.Should().Throw<DomainException>()
            .WithMessage("Collection name must be between 3 and 80 characters*");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_BlankOwnerId_ThrowsDomainException(string? ownerId)
    {
        // Arrange
        var act = () => new Collection("Morning motivation", ownerId);

        // Act + Assert
        act.Should().Throw<DomainException>().WithMessage("OwnerId is required.");
    }

    // ---------- AddItem ----------

    [Fact]
    public void AddItem_ValidQuote_AddsItemWithTimeFromClock()
    {
        // Arrange
        var now = new DateTimeOffset(2026, 12, 9, 10, 30, 0, TimeSpan.Zero);
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(now);
        var collection = new Collection("Morning motivation", "local:1");

        // Act
        collection.AddItem(7, clock);

        // Assert
        collection.Items.Should().ContainSingle()
            .Which.Should().Be(new CollectionItem(7, now.UtcDateTime));
    }

    [Fact]
    public void AddItem_ClockMovesBetweenCalls_EachItemKeepsItsOwnTime()
    {
        // Arrange: the fake clock returns 10:00 the first time and 10:05 the second time.
        var first = new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);
        var second = first.AddMinutes(5);
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(first, second);
        var collection = new Collection("Morning motivation", "local:1");

        // Act
        collection.AddItem(1, clock);
        collection.AddItem(2, clock);

        // Assert
        collection.Items.Should().Equal(
            new CollectionItem(1, first.UtcDateTime),
            new CollectionItem(2, second.UtcDateTime));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void AddItem_QuoteIdNotPositive_ThrowsDomainException(int quoteId)
    {
        // Arrange
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero));
        var collection = new Collection("Morning motivation", "local:1");
        var act = () => collection.AddItem(quoteId, clock);

        // Act + Assert
        act.Should().Throw<DomainException>().WithMessage("QuoteId must be a positive number.");
    }

    [Fact]
    public void AddItem_QuoteAlreadyInCollection_ThrowsDomainException()
    {
        // Arrange
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero));
        var collection = new Collection("Morning motivation", "local:1");
        collection.AddItem(7, clock);
        var act = () => collection.AddItem(7, clock);

        // Act + Assert
        act.Should().Throw<DomainException>().WithMessage("Quote 7 is already in this collection.");
    }

    [Fact]
    public void AddItem_CollectionHas49Items_AddsThe50th()
    {
        // Arrange
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero));
        var collection = new Collection("Morning motivation", "local:1");
        for (var quoteId = 1; quoteId <= 49; quoteId++)
            collection.AddItem(quoteId, clock);

        // Act
        collection.AddItem(50, clock);

        // Assert
        collection.Items.Should().HaveCount(50);
    }

    [Fact]
    public void AddItem_CollectionHas50Items_ThrowsDomainException()
    {
        // Arrange
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero));
        var collection = new Collection("Morning motivation", "local:1");
        for (var quoteId = 1; quoteId <= 50; quoteId++)
            collection.AddItem(quoteId, clock);
        var act = () => collection.AddItem(51, clock);

        // Act + Assert
        act.Should().Throw<DomainException>()
            .WithMessage("A collection cannot contain more than 50 quotes.");
        collection.Items.Should().HaveCount(50);
    }

    [Fact]
    public void AddItem_NullClock_ThrowsArgumentNullException()
    {
        // Arrange
        var collection = new Collection("Morning motivation", "local:1");
        var act = () => collection.AddItem(7, null!);

        // Act + Assert
        act.Should().Throw<ArgumentNullException>().WithParameterName("clock");
    }

    // ---------- Contains ----------

    [Fact]
    public void Contains_QuoteWasAdded_ReturnsTrue()
    {
        // Arrange
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero));
        var collection = new Collection("Morning motivation", "local:1");
        collection.AddItem(7, clock);

        // Act
        var contains = collection.Contains(7);

        // Assert
        contains.Should().BeTrue();
    }

    [Fact]
    public void Contains_QuoteWasNotAdded_ReturnsFalse()
    {
        // Arrange
        var collection = new Collection("Morning motivation", "local:1");

        // Act
        var contains = collection.Contains(7);

        // Assert
        contains.Should().BeFalse();
    }

    // ---------- RemoveItem ----------

    [Fact]
    public void RemoveItem_QuoteInCollection_RemovesIt()
    {
        // Arrange
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero));
        var collection = new Collection("Morning motivation", "local:1");
        collection.AddItem(7, clock);

        // Act
        collection.RemoveItem(7);

        // Assert
        collection.Items.Should().BeEmpty();
    }

    [Fact]
    public void RemoveItem_QuoteNotInCollection_ThrowsDomainException()
    {
        // Arrange
        var collection = new Collection("Morning motivation", "local:1");
        var act = () => collection.RemoveItem(99);

        // Act + Assert
        act.Should().Throw<DomainException>().WithMessage("Quote 99 is not in this collection.");
    }
}
