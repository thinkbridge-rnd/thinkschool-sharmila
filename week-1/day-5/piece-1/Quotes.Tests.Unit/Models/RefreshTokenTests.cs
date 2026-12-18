using FluentAssertions;
using QuotesApi.Models;

namespace Quotes.Tests.Unit.Models;

/// <summary>
/// Unit tests for RefreshToken, including the reuse-detection decision (Check).
/// A token is "reused" when it was already used for a refresh (it has a ReplacedByToken link)
/// and someone presents it again. Check must report that case before any other case,
/// because RefreshTokenService reacts to it by revoking the whole token family.
/// All times are fixed values, so the tests give the same result on any day.
/// </summary>
public class RefreshTokenTests
{
    // ---------- Create ----------

    [Fact]
    public void Create_ValidValues_StartsActiveAndNotReplaced()
    {
        // Arrange
        var expiresAt = new DateTimeOffset(2026, 12, 16, 10, 0, 0, TimeSpan.Zero);

        // Act
        var token = RefreshToken.Create("hash-a", 1, expiresAt);

        // Assert
        token.Token.Should().Be("hash-a");
        token.UserId.Should().Be(1);
        token.ExpiresAt.Should().Be(expiresAt);
        token.RevokedAt.Should().BeNull();
        token.ReplacedByToken.Should().BeNull();
        token.IsRevoked.Should().BeFalse();
        token.WasReplaced.Should().BeFalse();
    }

    // ---------- IsExpired ----------

    [Theory]
    [InlineData(-1, false)] // one second before the expiry time
    [InlineData(0, true)]   // exactly at the expiry time (the rule is now >= ExpiresAt)
    [InlineData(1, true)]   // one second after the expiry time
    public void IsExpired_NowComparedToExpiresAt_ReturnsExpected(int secondsAfterExpiry, bool expected)
    {
        // Arrange
        var expiresAt = new DateTimeOffset(2026, 12, 16, 10, 0, 0, TimeSpan.Zero);
        var token = RefreshToken.Create("hash-a", 1, expiresAt);
        var now = expiresAt.AddSeconds(secondsAfterExpiry);

        // Act
        var isExpired = token.IsExpired(now);

        // Assert
        isExpired.Should().Be(expected);
    }

    // ---------- Revoke ----------

    [Fact]
    public void Revoke_ActiveTokenWithReplacement_SetsRevokedAtAndLink()
    {
        // Arrange: this is what a refresh does to the old token.
        var token = RefreshToken.Create("hash-a", 1, new DateTimeOffset(2026, 12, 16, 10, 0, 0, TimeSpan.Zero));
        var now = new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

        // Act
        token.Revoke(now, "hash-b");

        // Assert
        token.RevokedAt.Should().Be(now);
        token.ReplacedByToken.Should().Be("hash-b");
        token.IsRevoked.Should().BeTrue();
        token.WasReplaced.Should().BeTrue();
    }

    [Fact]
    public void Revoke_ActiveTokenWithoutReplacement_IsRevokedButNotReplaced()
    {
        // Arrange: this is what a logout does.
        var token = RefreshToken.Create("hash-a", 1, new DateTimeOffset(2026, 12, 16, 10, 0, 0, TimeSpan.Zero));
        var now = new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

        // Act
        token.Revoke(now);

        // Assert
        token.IsRevoked.Should().BeTrue();
        token.WasReplaced.Should().BeFalse();
    }

    [Fact]
    public void Revoke_AlreadyRevokedToken_KeepsOriginalTimeAndLink()
    {
        // Arrange
        var token = RefreshToken.Create("hash-a", 1, new DateTimeOffset(2026, 12, 16, 10, 0, 0, TimeSpan.Zero));
        var firstRevoke = new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);
        var secondRevoke = firstRevoke.AddHours(1);
        token.Revoke(firstRevoke, "hash-b");

        // Act
        token.Revoke(secondRevoke, "hash-c");

        // Assert: the chain A -> B must not be broken by a second revoke.
        token.RevokedAt.Should().Be(firstRevoke);
        token.ReplacedByToken.Should().Be("hash-b");
    }

    // ---------- Check (the reuse-detection decision) ----------

    [Fact]
    public void Check_FreshToken_ReturnsUsable()
    {
        // Arrange
        var token = RefreshToken.Create("hash-a", 1, new DateTimeOffset(2026, 12, 16, 10, 0, 0, TimeSpan.Zero));
        var now = new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

        // Act
        var status = token.Check(now);

        // Assert
        status.Should().Be(RefreshTokenStatus.Usable);
    }

    [Fact]
    public void Check_TokenAlreadyUsedForRefresh_ReturnsReused()
    {
        // Arrange: token A was used once and replaced by B. Now A is presented again.
        var token = RefreshToken.Create("hash-a", 1, new DateTimeOffset(2026, 12, 16, 10, 0, 0, TimeSpan.Zero));
        var refreshedAt = new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);
        token.Revoke(refreshedAt, "hash-b");
        var now = refreshedAt.AddMinutes(5);

        // Act
        var status = token.Check(now);

        // Assert
        status.Should().Be(RefreshTokenStatus.Reused);
    }

    [Fact]
    public void Check_UsedTokenPresentedAfterExpiry_StillReturnsReused()
    {
        // Arrange: a leaked token must trigger the family revoke even after it has expired,
        // otherwise an attacker's newer tokens would stay active.
        var expiresAt = new DateTimeOffset(2026, 12, 16, 10, 0, 0, TimeSpan.Zero);
        var token = RefreshToken.Create("hash-a", 1, expiresAt);
        token.Revoke(new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero), "hash-b");
        var now = expiresAt.AddDays(1);

        // Act
        var status = token.Check(now);

        // Assert
        status.Should().Be(RefreshTokenStatus.Reused);
    }

    [Fact]
    public void Check_TokenRevokedByLogout_ReturnsRevoked()
    {
        // Arrange
        var token = RefreshToken.Create("hash-a", 1, new DateTimeOffset(2026, 12, 16, 10, 0, 0, TimeSpan.Zero));
        var loggedOutAt = new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);
        token.Revoke(loggedOutAt);
        var now = loggedOutAt.AddMinutes(5);

        // Act
        var status = token.Check(now);

        // Assert: a logout is NOT reuse, so no family revoke.
        status.Should().Be(RefreshTokenStatus.Revoked);
    }

    [Fact]
    public void Check_LoggedOutTokenPresentedAfterExpiry_ReturnsRevoked()
    {
        // Arrange
        var expiresAt = new DateTimeOffset(2026, 12, 16, 10, 0, 0, TimeSpan.Zero);
        var token = RefreshToken.Create("hash-a", 1, expiresAt);
        token.Revoke(new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero));
        var now = expiresAt.AddDays(1);

        // Act
        var status = token.Check(now);

        // Assert
        status.Should().Be(RefreshTokenStatus.Revoked);
    }

    [Theory]
    [InlineData(0)] // exactly at the expiry time
    [InlineData(1)] // one second later
    public void Check_UnusedTokenAtOrAfterExpiry_ReturnsExpired(int secondsAfterExpiry)
    {
        // Arrange
        var expiresAt = new DateTimeOffset(2026, 12, 16, 10, 0, 0, TimeSpan.Zero);
        var token = RefreshToken.Create("hash-a", 1, expiresAt);
        var now = expiresAt.AddSeconds(secondsAfterExpiry);

        // Act
        var status = token.Check(now);

        // Assert
        status.Should().Be(RefreshTokenStatus.Expired);
    }
}
