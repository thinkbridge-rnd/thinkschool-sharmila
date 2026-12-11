using FluentAssertions;
using QuotesApi.Contracts;
using QuotesApi.Validation;

namespace Quotes.Tests.Unit.Validation;

/// <summary>
/// Unit tests for LoginRequestValidator: every branch of the email and password rules.
/// </summary>
public class LoginRequestValidatorTests
{
    [Fact]
    public void Validate_EmailAndPasswordGiven_ReturnsNoErrors()
    {
        // Arrange
        var request = new LoginRequest("ana@example.com", "Secret123!");

        // Act
        var errors = LoginRequestValidator.Validate(request);

        // Assert
        errors.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_BlankEmail_ReturnsEmailError(string? email)
    {
        // Arrange
        var request = new LoginRequest(email, "Secret123!");

        // Act
        var errors = LoginRequestValidator.Validate(request);

        // Assert
        errors.Should().HaveCount(1);
        errors.Should().ContainKey("email")
            .WhoseValue.Should().Equal("Email is required.");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Validate_MissingPassword_ReturnsPasswordError(string? password)
    {
        // Arrange
        var request = new LoginRequest("ana@example.com", password);

        // Act
        var errors = LoginRequestValidator.Validate(request);

        // Assert
        errors.Should().HaveCount(1);
        errors.Should().ContainKey("password")
            .WhoseValue.Should().Equal("Password is required.");
    }

    [Fact]
    public void Validate_PasswordOfOnlySpaces_ReturnsNoErrors()
    {
        // Arrange: spaces are allowed characters in a password; BCrypt decides if it is right.
        var request = new LoginRequest("ana@example.com", "   ");

        // Act
        var errors = LoginRequestValidator.Validate(request);

        // Assert
        errors.Should().BeEmpty();
    }

    [Fact]
    public void Validate_EmailAndPasswordBothMissing_ReturnsBothErrors()
    {
        // Arrange
        var request = new LoginRequest(null, null);

        // Act
        var errors = LoginRequestValidator.Validate(request);

        // Assert
        errors.Keys.Should().BeEquivalentTo("email", "password");
    }
}
