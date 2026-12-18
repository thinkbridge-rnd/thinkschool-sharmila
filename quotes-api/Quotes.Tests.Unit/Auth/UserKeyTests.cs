using System.Security.Claims;
using FluentAssertions;
using QuotesApi.Auth;

namespace Quotes.Tests.Unit.Auth;

/// <summary>
/// Unit tests for UserKey.From: turns the signed-in user into "entra:{oid}", "local:{sub}" or null.
/// </summary>
public class UserKeyTests
{
    [Fact]
    public void From_OnlyOidClaim_ReturnsEntraKey()
    {
        // Arrange
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("oid", "aaaa-bbbb")], authenticationType: "Test"));

        // Act
        var key = UserKey.From(user);

        // Assert
        key.Should().Be("entra:aaaa-bbbb");
    }

    [Fact]
    public void From_OnlySubClaim_ReturnsLocalKey()
    {
        // Arrange
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("sub", "1")], authenticationType: "Test"));

        // Act
        var key = UserKey.From(user);

        // Assert
        key.Should().Be("local:1");
    }

    [Fact]
    public void From_BothOidAndSub_PrefersOid()
    {
        // Arrange: Entra tokens have both claims; oid is the stable id of the person.
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("sub", "per-app-subject"), new Claim("oid", "aaaa-bbbb")], authenticationType: "Test"));

        // Act
        var key = UserKey.From(user);

        // Assert
        key.Should().Be("entra:aaaa-bbbb");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void From_BlankOid_FallsBackToSub(string oid)
    {
        // Arrange
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("oid", oid), new Claim("sub", "1")], authenticationType: "Test"));

        // Act
        var key = UserKey.From(user);

        // Assert
        key.Should().Be("local:1");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void From_BlankSubAndNoOid_ReturnsNull(string sub)
    {
        // Arrange
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("sub", sub)], authenticationType: "Test"));

        // Act
        var key = UserKey.From(user);

        // Assert
        key.Should().BeNull();
    }

    [Fact]
    public void From_NoIdClaims_ReturnsNull()
    {
        // Arrange
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("email", "ana@example.com")], authenticationType: "Test"));

        // Act
        var key = UserKey.From(user);

        // Assert
        key.Should().BeNull();
    }
}
