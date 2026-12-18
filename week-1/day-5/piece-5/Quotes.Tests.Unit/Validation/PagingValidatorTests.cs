using FluentAssertions;
using QuotesApi.Validation;

namespace Quotes.Tests.Unit.Validation;

/// <summary>
/// Unit tests for PagingValidator: every branch of the page and size rules,
/// including the exact boundaries (page 1, size 1 and size 100).
/// </summary>
public class PagingValidatorTests
{
    [Theory]
    [InlineData(1, 1)]
    [InlineData(1, 10)]
    [InlineData(5, 100)]
    public void Validate_PageAndSizeInRange_ReturnsNoErrors(int page, int size)
    {
        // Arrange + Act
        var errors = PagingValidator.Validate(page, size);

        // Assert
        errors.Should().BeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Validate_PageBelow1_ReturnsPageError(int page)
    {
        // Arrange
        var size = 10;

        // Act
        var errors = PagingValidator.Validate(page, size);

        // Assert
        errors.Should().HaveCount(1);
        errors.Should().ContainKey("page")
            .WhoseValue.Should().Equal("Page must be 1 or greater.");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(101)]
    public void Validate_SizeOutOfRange_ReturnsSizeError(int size)
    {
        // Arrange
        var page = 1;

        // Act
        var errors = PagingValidator.Validate(page, size);

        // Assert
        errors.Should().HaveCount(1);
        errors.Should().ContainKey("size")
            .WhoseValue.Should().Equal("Size must be between 1 and 100.");
    }

    [Fact]
    public void Validate_PageAndSizeBothInvalid_ReturnsBothErrors()
    {
        // Arrange
        var page = 0;
        var size = 101;

        // Act
        var errors = PagingValidator.Validate(page, size);

        // Assert
        errors.Keys.Should().BeEquivalentTo("page", "size");
    }

    [Fact]
    public void Validate_DefaultPageAndSize_ReturnsNoErrors()
    {
        // Arrange: these are what the endpoint uses when ?page= and ?size= are missing.
        var page = PagingValidator.DefaultPage;
        var size = PagingValidator.DefaultPageSize;

        // Act
        var errors = PagingValidator.Validate(page, size);

        // Assert
        errors.Should().BeEmpty();
    }
}
