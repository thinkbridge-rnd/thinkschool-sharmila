using System.Security.Cryptography;
using FluentAssertions;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Auth;

namespace Quotes.Tests.Unit.Auth;

/// <summary>
/// Unit tests for JwtSchemeSelector.SelectScheme: reads the token's "iss" claim and picks
/// which scheme checks it. Every path that is not "a readable JWT from our Entra tenant"
/// must go to the Local scheme (which then answers 401), never throw.
/// </summary>
public class JwtSchemeSelectorTests
{
    private const string EntraIssuer =
        "https://login.microsoftonline.com/11111111-1111-1111-1111-111111111111/v2.0";

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void SelectScheme_NoAuthorizationHeader_ReturnsLocal(string? header)
    {
        // Arrange + Act
        var scheme = JwtSchemeSelector.SelectScheme(header, EntraIssuer);

        // Assert
        scheme.Should().Be(AuthSchemes.Local);
    }

    [Fact]
    public void SelectScheme_NotBearerHeader_ReturnsLocal()
    {
        // Arrange
        var header = "Basic dXNlcjpwYXNzd29yZA==";

        // Act
        var scheme = JwtSchemeSelector.SelectScheme(header, EntraIssuer);

        // Assert
        scheme.Should().Be(AuthSchemes.Local);
    }

    [Theory]
    [InlineData("Bearer ")]
    [InlineData("Bearer abc123")]
    public void SelectScheme_BearerValueIsNotJwt_ReturnsLocal(string header)
    {
        // Arrange + Act
        var scheme = JwtSchemeSelector.SelectScheme(header, EntraIssuer);

        // Assert
        scheme.Should().Be(AuthSchemes.Local);
    }

    [Fact]
    public void SelectScheme_BrokenTokenThatLooksLikeJwt_ReturnsLocal()
    {
        // Arrange: three dot-separated parts, but the parts are not real Base64Url JSON.
        var header = "Bearer aaa.bbb.ccc";

        // Act
        var scheme = JwtSchemeSelector.SelectScheme(header, EntraIssuer);

        // Assert: no exception (no 500), just the local scheme.
        scheme.Should().Be(AuthSchemes.Local);
    }

    [Fact]
    public void SelectScheme_JwtFromOurEntraTenant_ReturnsEntra()
    {
        // Arrange
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = EntraIssuer,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32)), SecurityAlgorithms.HmacSha256)
        });
        var header = "Bearer " + token;

        // Act
        var scheme = JwtSchemeSelector.SelectScheme(header, EntraIssuer);

        // Assert
        scheme.Should().Be(AuthSchemes.Entra);
    }

    [Fact]
    public void SelectScheme_LowercaseBearerPrefix_StillReadsToken()
    {
        // Arrange: the "Bearer" word is compared without caring about case.
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = EntraIssuer,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32)), SecurityAlgorithms.HmacSha256)
        });
        var header = "bearer " + token;

        // Act
        var scheme = JwtSchemeSelector.SelectScheme(header, EntraIssuer);

        // Assert
        scheme.Should().Be(AuthSchemes.Entra);
    }

    [Theory]
    [InlineData("quotes-api")] // our own tokens
    [InlineData("https://login.microsoftonline.com/99999999-9999-9999-9999-999999999999/v2.0")] // another tenant
    [InlineData("HTTPS://LOGIN.MICROSOFTONLINE.COM/11111111-1111-1111-1111-111111111111/V2.0")] // case differs
    public void SelectScheme_JwtFromAnyOtherIssuer_ReturnsLocal(string issuer)
    {
        // Arrange
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32)), SecurityAlgorithms.HmacSha256)
        });
        var header = "Bearer " + token;

        // Act
        var scheme = JwtSchemeSelector.SelectScheme(header, EntraIssuer);

        // Assert
        scheme.Should().Be(AuthSchemes.Local);
    }
}
