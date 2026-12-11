using FluentAssertions;
using QuotesApi.Auth;

namespace Quotes.Tests.Unit.Auth;

/// <summary>
/// Unit tests for JwtOptions.TryGetKeyBytes, the validator that startup uses to refuse
/// a missing, broken or too-short signing key. One test (or theory) per branch.
/// </summary>
public class JwtOptionsTests
{
    [Fact]
    public void Constructor_NoValuesSet_UsesDefaultLifetimes()
    {
        // Arrange + Act
        var options = new JwtOptions();

        // Assert
        options.AccessTokenLifetime.Should().Be(TimeSpan.FromMinutes(15));
        options.RefreshTokenLifetime.Should().Be(TimeSpan.FromDays(7));
    }

    [Fact]
    public void ToString_KeySet_DoesNotContainTheKey()
    {
        // Arrange: a record's generated ToString() prints every property. JwtOptions replaces
        // that list so the signing key never ends up in a log line.
        var signingKey = Convert.ToBase64String(new byte[32]);
        var options = new JwtOptions { Issuer = "quotes-api", SigningKey = signingKey };

        // Act
        var text = options.ToString();

        // Assert
        text.Should().Contain("quotes-api");
        text.Should().NotContain(signingKey);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void TryGetKeyBytes_BlankKey_ReturnsNull(string signingKey)
    {
        // Arrange
        var options = new JwtOptions { SigningKey = signingKey };

        // Act
        var bytes = options.TryGetKeyBytes();

        // Assert
        bytes.Should().BeNull();
    }

    [Theory]
    [InlineData("not base64!")]
    [InlineData("abc")] // wrong length for Base64
    public void TryGetKeyBytes_NotBase64_ReturnsNull(string signingKey)
    {
        // Arrange
        var options = new JwtOptions { SigningKey = signingKey };

        // Act
        var bytes = options.TryGetKeyBytes();

        // Assert
        bytes.Should().BeNull();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(31)]
    public void TryGetKeyBytes_KeyShorterThan32Bytes_ReturnsNull(int keyLength)
    {
        // Arrange
        var key = Enumerable.Range(0, keyLength).Select(i => (byte)i).ToArray();
        var options = new JwtOptions { SigningKey = Convert.ToBase64String(key) };

        // Act
        var bytes = options.TryGetKeyBytes();

        // Assert
        bytes.Should().BeNull();
    }

    [Theory]
    [InlineData(32)]
    [InlineData(64)]
    public void TryGetKeyBytes_KeyOf32BytesOrMore_ReturnsDecodedBytes(int keyLength)
    {
        // Arrange
        var key = Enumerable.Range(0, keyLength).Select(i => (byte)i).ToArray();
        var options = new JwtOptions { SigningKey = Convert.ToBase64String(key) };

        // Act
        var bytes = options.TryGetKeyBytes();

        // Assert
        bytes.Should().Equal(key);
    }
}
