using System.Security.Claims;
using FluentAssertions;
using QuotesApi.Auth;

namespace Quotes.Tests.Unit.Auth;

/// <summary>
/// Unit tests for QuoteScopes.Has: does the user's token list this exact scope?
/// Scopes arrive as ONE space-separated string, in the "scope" claim (our own tokens)
/// or the "scp" claim (Entra tokens).
/// </summary>
public class QuoteScopesTests
{
    [Theory]
    [InlineData("quotes.write")]
    [InlineData("quotes.read quotes.write")]
    [InlineData("quotes.write quotes.read")]
    [InlineData("quotes.read  quotes.write")] // two spaces between scopes
    public void Has_LocalScopeClaimListsScope_ReturnsTrue(string scopeClaimValue)
    {
        // Arrange
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("scope", scopeClaimValue)], authenticationType: "Test"));

        // Act
        var hasScope = QuoteScopes.Has(user, QuoteScopes.Write);

        // Assert
        hasScope.Should().BeTrue();
    }

    [Fact]
    public void Has_EntraScpClaimListsScope_ReturnsTrue()
    {
        // Arrange
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("scp", "quotes.read quotes.write")], authenticationType: "Test"));

        // Act
        var hasScope = QuoteScopes.Has(user, QuoteScopes.Write);

        // Assert
        hasScope.Should().BeTrue();
    }

    [Theory]
    [InlineData("quotes.writer")] // longer name that starts with the scope
    [InlineData("Quotes.Write")]  // different case
    [InlineData("quotes.read")]   // a different scope
    [InlineData("quotes")]        // only part of the name
    [InlineData("")]
    public void Has_ScopeNotListedExactly_ReturnsFalse(string scopeClaimValue)
    {
        // Arrange
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("scope", scopeClaimValue)], authenticationType: "Test"));

        // Act
        var hasScope = QuoteScopes.Has(user, QuoteScopes.Write);

        // Assert
        hasScope.Should().BeFalse();
    }

    [Fact]
    public void Has_ScopeInOtherClaimType_ReturnsFalse()
    {
        // Arrange: only "scope" and "scp" count, not e.g. a role claim.
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("roles", "quotes.write")], authenticationType: "Test"));

        // Act
        var hasScope = QuoteScopes.Has(user, QuoteScopes.Write);

        // Assert
        hasScope.Should().BeFalse();
    }

    [Fact]
    public void Has_UserWithoutClaims_ReturnsFalse()
    {
        // Arrange
        var user = new ClaimsPrincipal(new ClaimsIdentity());

        // Act
        var hasScope = QuoteScopes.Has(user, QuoteScopes.Write);

        // Assert
        hasScope.Should().BeFalse();
    }
}
