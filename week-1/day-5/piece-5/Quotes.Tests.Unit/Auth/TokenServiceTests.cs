using System.Security.Cryptography;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.JsonWebTokens;
using NSubstitute;
using QuotesApi.Auth;
using QuotesApi.Models;
using QuotesApi.Time;

namespace Quotes.Tests.Unit.Auth;

/// <summary>
/// Unit tests for TokenService. CreateAccessToken reads "now" from IClock, so each test
/// gives it a fake clock frozen at a known time and then checks the times inside the token.
/// The token is only READ here (ReadJsonWebToken), not validated: these tests are about what
/// TokenService puts into the token, not about checking signatures.
/// </summary>
public class TokenServiceTests
{
    // ---------- CreateAccessToken (uses IClock) ----------

    [Fact]
    public void CreateAccessToken_FixedClock_SetsIssuedAtAndNotBeforeToClockTime()
    {
        // Arrange
        var now = new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(now);
        var options = new TestOptionsMonitor<JwtOptions>(new JwtOptions
        {
            Issuer = "quotes-api",
            Audience = "quotes-api",
            SigningKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            AccessTokenLifetime = TimeSpan.FromMinutes(15)
        });
        var service = new TokenService(options, clock, NullLogger<TokenService>.Instance);
        var user = User.Create("ana@example.com", "password-hash");

        // Act
        var token = service.CreateAccessToken(user);

        // Assert
        var jwt = new JsonWebTokenHandler().ReadJsonWebToken(token);
        jwt.IssuedAt.Should().Be(now.UtcDateTime);
        jwt.ValidFrom.Should().Be(now.UtcDateTime);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(15)]
    [InlineData(60)]
    public void CreateAccessToken_ConfiguredLifetime_ExpiresThatManyMinutesAfterClockTime(int minutes)
    {
        // Arrange
        var now = new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(now);
        var options = new TestOptionsMonitor<JwtOptions>(new JwtOptions
        {
            Issuer = "quotes-api",
            Audience = "quotes-api",
            SigningKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            AccessTokenLifetime = TimeSpan.FromMinutes(minutes)
        });
        var service = new TokenService(options, clock, NullLogger<TokenService>.Instance);
        var user = User.Create("ana@example.com", "password-hash");

        // Act
        var token = service.CreateAccessToken(user);

        // Assert
        var jwt = new JsonWebTokenHandler().ReadJsonWebToken(token);
        jwt.ValidTo.Should().Be(now.UtcDateTime.AddMinutes(minutes));
    }

    [Fact]
    public void CreateAccessToken_ClockInThePast_CreatesTokenThatIsAlreadyExpired()
    {
        // Arrange: this is why TokenService uses IClock. A clock set one hour back
        // gives a 15-minute token that expired 45 minutes ago.
        var past = new DateTimeOffset(2026, 12, 9, 9, 0, 0, TimeSpan.Zero);
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(past);
        var options = new TestOptionsMonitor<JwtOptions>(new JwtOptions
        {
            Issuer = "quotes-api",
            Audience = "quotes-api",
            SigningKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            AccessTokenLifetime = TimeSpan.FromMinutes(15)
        });
        var service = new TokenService(options, clock, NullLogger<TokenService>.Instance);
        var user = User.Create("ana@example.com", "password-hash");
        var realNow = new DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);

        // Act
        var token = service.CreateAccessToken(user);

        // Assert
        var jwt = new JsonWebTokenHandler().ReadJsonWebToken(token);
        jwt.ValidTo.Should().BeBefore(realNow);
    }

    [Fact]
    public void CreateAccessToken_NoScopesGiven_AddsDefaultLocalScopes()
    {
        // Arrange
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero));
        var options = new TestOptionsMonitor<JwtOptions>(new JwtOptions
        {
            Issuer = "quotes-api",
            Audience = "quotes-api",
            SigningKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            AccessTokenLifetime = TimeSpan.FromMinutes(15)
        });
        var service = new TokenService(options, clock, NullLogger<TokenService>.Instance);
        var user = User.Create("ana@example.com", "password-hash");

        // Act
        var token = service.CreateAccessToken(user);

        // Assert
        var jwt = new JsonWebTokenHandler().ReadJsonWebToken(token);
        jwt.Claims.Single(c => c.Type == "scope").Value.Should().Be("quotes.read quotes.write");
    }

    [Fact]
    public void CreateAccessToken_ScopesGiven_AddsOnlyThoseScopes()
    {
        // Arrange
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero));
        var options = new TestOptionsMonitor<JwtOptions>(new JwtOptions
        {
            Issuer = "quotes-api",
            Audience = "quotes-api",
            SigningKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            AccessTokenLifetime = TimeSpan.FromMinutes(15)
        });
        var service = new TokenService(options, clock, NullLogger<TokenService>.Instance);
        var user = User.Create("ana@example.com", "password-hash");

        // Act
        var token = service.CreateAccessToken(user, scopes: "quotes.read");

        // Assert
        var jwt = new JsonWebTokenHandler().ReadJsonWebToken(token);
        jwt.Claims.Single(c => c.Type == "scope").Value.Should().Be("quotes.read");
    }

    [Fact]
    public void CreateAccessToken_ValidUser_SetsIssuerAudienceAndEmail()
    {
        // Arrange
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero));
        var options = new TestOptionsMonitor<JwtOptions>(new JwtOptions
        {
            Issuer = "quotes-api-issuer",
            Audience = "quotes-api-audience",
            SigningKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            AccessTokenLifetime = TimeSpan.FromMinutes(15)
        });
        var service = new TokenService(options, clock, NullLogger<TokenService>.Instance);
        var user = User.Create("Ana@Example.com", "password-hash");

        // Act
        var token = service.CreateAccessToken(user);

        // Assert
        var jwt = new JsonWebTokenHandler().ReadJsonWebToken(token);
        jwt.Issuer.Should().Be("quotes-api-issuer");
        jwt.Audiences.Should().Equal("quotes-api-audience");
        jwt.Claims.Single(c => c.Type == "email").Value.Should().Be("ana@example.com");
    }

    [Fact]
    public void AccessTokenLifetime_ConfiguredMinutes_ReturnsSameTimeSpan()
    {
        // Arrange
        var clock = Substitute.For<IClock>();
        var options = new TestOptionsMonitor<JwtOptions>(new JwtOptions
        {
            Issuer = "quotes-api",
            Audience = "quotes-api",
            SigningKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            AccessTokenLifetime = TimeSpan.FromMinutes(20)
        });
        var service = new TokenService(options, clock, NullLogger<TokenService>.Instance);

        // Act
        var lifetime = service.AccessTokenLifetime;

        // Assert
        lifetime.Should().Be(TimeSpan.FromMinutes(20));
    }

    // ---------- IOptionsMonitor: settings changed while the app runs ----------

    [Fact]
    public void AccessTokenLifetime_SettingsChangedWhileRunning_UsesNewLifetimeWithoutRestart()
    {
        // Arrange: TokenService is a singleton, created once. Change() acts like saving a new
        // Jwt:AccessTokenLifetime in appsettings.json while the app is running.
        var clock = Substitute.For<IClock>();
        var start = new JwtOptions
        {
            Issuer = "quotes-api",
            Audience = "quotes-api",
            SigningKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            AccessTokenLifetime = TimeSpan.FromMinutes(15)
        };
        var options = new TestOptionsMonitor<JwtOptions>(start);
        var service = new TokenService(options, clock, NullLogger<TokenService>.Instance);

        // Act
        options.Change(start with { AccessTokenLifetime = TimeSpan.FromMinutes(5) });

        // Assert
        service.AccessTokenLifetime.Should().Be(TimeSpan.FromMinutes(5));
    }

    [Fact]
    public void CreateAccessToken_IssuerChangedWhileRunning_KeepsStartupIssuer()
    {
        // Arrange: the JWT check reads Issuer and Audience once at startup, so TokenService must
        // keep using the startup values too. Otherwise new tokens would fail the check with 401.
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero));
        var start = new JwtOptions
        {
            Issuer = "issuer-at-startup",
            Audience = "quotes-api",
            SigningKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
        };
        var options = new TestOptionsMonitor<JwtOptions>(start);
        var service = new TokenService(options, clock, NullLogger<TokenService>.Instance);
        options.Change(start with { Issuer = "changed-issuer" });

        // Act
        var token = service.CreateAccessToken(User.Create("ana@example.com", "password-hash"));

        // Assert
        new JsonWebTokenHandler().ReadJsonWebToken(token).Issuer.Should().Be("issuer-at-startup");
    }

    // ---------- Refresh token helpers (static, no clock) ----------

    [Fact]
    public void CreateRefreshToken_CalledTwice_ReturnsDifferentTokens()
    {
        // Arrange + Act
        var first = TokenService.CreateRefreshToken();
        var second = TokenService.CreateRefreshToken();

        // Assert
        first.Should().NotBe(second);
    }

    [Fact]
    public void CreateRefreshToken_AnyCall_Returns43CharBase64UrlText()
    {
        // Arrange + Act: 32 random bytes in Base64Url are 43 characters, with no '+', '/' or '='.
        var token = TokenService.CreateRefreshToken();

        // Assert
        token.Should().MatchRegex("^[A-Za-z0-9_-]{43}$");
    }

    [Fact]
    public void HashRefreshToken_KnownInput_ReturnsKnownSha256Hex()
    {
        // Arrange: the official SHA-256 test value for "abc".
        var input = "abc";
        var expected = "BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD";

        // Act
        var hash = TokenService.HashRefreshToken(input);

        // Assert
        hash.Should().Be(expected);
    }

    [Fact]
    public void HashRefreshToken_SameInputTwice_ReturnsSameHash()
    {
        // Arrange: the same hash every time is what lets the service find the row by its hash.
        var token = "some-refresh-token";

        // Act
        var first = TokenService.HashRefreshToken(token);
        var second = TokenService.HashRefreshToken(token);

        // Assert
        first.Should().Be(second);
    }

    [Fact]
    public void HashRefreshToken_DifferentInputs_ReturnDifferentHashes()
    {
        // Arrange
        var tokenA = "refresh-token-a";
        var tokenB = "refresh-token-b";

        // Act
        var hashA = TokenService.HashRefreshToken(tokenA);
        var hashB = TokenService.HashRefreshToken(tokenB);

        // Assert
        hashA.Should().NotBe(hashB);
        hashA.Should().HaveLength(64);
    }
}
