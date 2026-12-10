using FluentAssertions;
using QuotesApi.Contracts;
using QuotesApi.Validation;

namespace Quotes.Tests.Unit.Validation;

/// <summary>
/// Unit tests for RefreshRequestValidator (used by refresh and logout).
/// </summary>
public class RefreshRequestValidatorTests
{
    [Fact]
    public void Validate_RefreshTokenGiven_ReturnsNoErrors()
    {
        // Arrange
        var request = new RefreshRequest("some-refresh-token");

        // Act
        var errors = RefreshRequestValidator.Validate(request);

        // Assert
        errors.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_BlankRefreshToken_ReturnsRefreshTokenError(string? refreshToken)
    {
        // Arrange
        var request = new RefreshRequest(refreshToken);

        // Act
        var errors = RefreshRequestValidator.Validate(request);

        // Assert
        errors.Should().HaveCount(1);
        errors.Should().ContainKey("refresh_token")
            .WhoseValue.Should().Equal("refresh_token is required.");
    }
}
