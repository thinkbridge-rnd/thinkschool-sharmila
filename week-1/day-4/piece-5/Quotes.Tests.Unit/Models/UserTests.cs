using FluentAssertions;
using QuotesApi.Models;

namespace Quotes.Tests.Unit.Models;

/// <summary>
/// Unit tests for User: the email is stored trimmed and lower-case, so "Me@Mail.com"
/// and "me@mail.com" are the same account.
/// </summary>
public class UserTests
{
    [Fact]
    public void Create_MixedCaseEmailWithSpaces_StoresTrimmedLowerCaseEmail()
    {
        // Arrange
        var email = "  Ana@Example.COM  ";

        // Act
        var user = User.Create(email, "password-hash");

        // Assert
        user.Email.Should().Be("ana@example.com");
    }

    [Fact]
    public void Create_AnyPasswordHash_StoresHashUnchanged()
    {
        // Arrange
        var passwordHash = "$2a$12$AbCdEfGhIjKlMnOpQrStUv";

        // Act
        var user = User.Create("ana@example.com", passwordHash);

        // Assert
        user.PasswordHash.Should().Be(passwordHash);
    }

    [Theory]
    [InlineData("ana@example.com", "ana@example.com")]
    [InlineData("ANA@EXAMPLE.COM", "ana@example.com")]
    [InlineData("  ana@example.com", "ana@example.com")]
    [InlineData("ana@example.com  ", "ana@example.com")]
    public void NormalizeEmail_AnyCaseOrSpaces_ReturnsTrimmedLowerCase(string email, string expected)
    {
        // Arrange + Act
        var normalized = User.NormalizeEmail(email);

        // Assert
        normalized.Should().Be(expected);
    }
}
