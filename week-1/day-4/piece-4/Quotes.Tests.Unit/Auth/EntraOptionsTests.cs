using FluentAssertions;
using QuotesApi.Auth;

namespace Quotes.Tests.Unit.Auth;

/// <summary>
/// Unit tests for EntraOptions: the IsValid validator (one test per condition)
/// and the Authority / Issuer addresses built from the settings.
/// </summary>
public class EntraOptionsTests
{
    [Fact]
    public void IsValid_AllValuesCorrect_ReturnsTrue()
    {
        // Arrange
        var options = new EntraOptions
        {
            Instance = "https://login.microsoftonline.com/",
            TenantId = "11111111-1111-1111-1111-111111111111",
            ClientId = "22222222-2222-2222-2222-222222222222",
            Audience = "22222222-2222-2222-2222-222222222222"
        };

        // Act
        var isValid = options.IsValid();

        // Assert
        isValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("my-tenant")]
    [InlineData("11111111-1111-1111-1111")]
    public void IsValid_TenantIdNotGuid_ReturnsFalse(string tenantId)
    {
        // Arrange
        var options = new EntraOptions
        {
            Instance = "https://login.microsoftonline.com/",
            TenantId = tenantId,
            ClientId = "22222222-2222-2222-2222-222222222222",
            Audience = "22222222-2222-2222-2222-222222222222"
        };

        // Act
        var isValid = options.IsValid();

        // Assert
        isValid.Should().BeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("quotes-api")]
    public void IsValid_ClientIdNotGuid_ReturnsFalse(string clientId)
    {
        // Arrange
        var options = new EntraOptions
        {
            Instance = "https://login.microsoftonline.com/",
            TenantId = "11111111-1111-1111-1111-111111111111",
            ClientId = clientId,
            Audience = "22222222-2222-2222-2222-222222222222"
        };

        // Act
        var isValid = options.IsValid();

        // Assert
        isValid.Should().BeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void IsValid_BlankAudience_ReturnsFalse(string audience)
    {
        // Arrange
        var options = new EntraOptions
        {
            Instance = "https://login.microsoftonline.com/",
            TenantId = "11111111-1111-1111-1111-111111111111",
            ClientId = "22222222-2222-2222-2222-222222222222",
            Audience = audience
        };

        // Act
        var isValid = options.IsValid();

        // Assert
        isValid.Should().BeFalse();
    }

    [Theory]
    [InlineData("http://login.microsoftonline.com/")] // not https
    [InlineData("login.microsoftonline.com")]         // not an absolute address
    [InlineData("")]
    public void IsValid_InstanceNotHttpsAddress_ReturnsFalse(string instance)
    {
        // Arrange
        var options = new EntraOptions
        {
            Instance = instance,
            TenantId = "11111111-1111-1111-1111-111111111111",
            ClientId = "22222222-2222-2222-2222-222222222222",
            Audience = "22222222-2222-2222-2222-222222222222"
        };

        // Act
        var isValid = options.IsValid();

        // Assert
        isValid.Should().BeFalse();
    }

    [Theory]
    [InlineData("https://login.microsoftonline.com/")]
    [InlineData("https://login.microsoftonline.com")]
    public void Authority_InstanceWithOrWithoutSlash_BuildsV2Address(string instance)
    {
        // Arrange
        var options = new EntraOptions
        {
            Instance = instance,
            TenantId = "11111111-1111-1111-1111-111111111111"
        };

        // Act
        var authority = options.Authority;

        // Assert
        authority.Should().Be("https://login.microsoftonline.com/11111111-1111-1111-1111-111111111111/v2.0");
    }

    [Fact]
    public void Issuer_TenantSet_IsSameAsAuthority()
    {
        // Arrange
        var options = new EntraOptions { TenantId = "11111111-1111-1111-1111-111111111111" };

        // Act
        var issuer = options.Issuer;

        // Assert
        issuer.Should().Be(options.Authority);
    }
}
