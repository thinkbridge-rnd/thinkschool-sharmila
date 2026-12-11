using Quotes.Tests.Integration.Infrastructure;
using QuotesApi.Contracts;

namespace Quotes.Tests.Integration.Tests;

/// <summary>
/// POST /api/auth/login, /api/auth/refresh and /api/auth/logout through the real pipeline.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class AuthEndpointTests : IntegrationTestBase
{
    public AuthEndpointTests(SqlServerFixture sqlServer) : base(sqlServer) { }

    // ---------- POST /api/auth/login ----------

    [Fact]
    public async Task Login_ValidCredentials_Returns200WithTokens()
    {
        // Arrange
        await SeedUserAsync(OwnerEmail);

        // Act
        var response = await Client.PostAsJsonAsync("/api/auth/login", new LoginRequest(OwnerEmail, Password));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<LoginResponse>();
        body!.AccessToken.Should().NotBeNullOrWhiteSpace();
        body.RefreshToken.Should().NotBeNullOrWhiteSpace();
        body.ExpiresIn.Should().Be(15 * 60); // Jwt:AccessTokenLifetime = "00:15:00" in appsettings.json
    }

    [Fact]
    public async Task Login_WrongPassword_Returns401ProblemDetails()
    {
        // Arrange
        await SeedUserAsync(OwnerEmail);

        // Act
        var response = await Client.PostAsJsonAsync(
            "/api/auth/login", new LoginRequest(OwnerEmail, "wrong password"));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var problem = await ReadProblemAsync(response);
        problem.Status.Should().Be(401);
        problem.Title.Should().Be("Login failed");
    }

    [Fact]
    public async Task Login_MissingEmailAndPassword_Returns400ValidationProblem()
    {
        // Act
        var response = await Client.PostAsJsonAsync("/api/auth/login", new LoginRequest(null, null));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await ReadProblemAsync(response);
        problem.Status.Should().Be(400);
        problem.Errors.Should().ContainKeys("email", "password");
    }

    // ---------- POST /api/auth/refresh ----------

    [Fact]
    public async Task Refresh_ValidToken_Returns200WithNewTokens()
    {
        // Arrange
        await SeedUserAsync(OwnerEmail);
        var login = await LoginAsync(Client, OwnerEmail);

        // Act
        var response = await Client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(login.RefreshToken));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<LoginResponse>();
        body!.AccessToken.Should().NotBeNullOrWhiteSpace();
        body.RefreshToken.Should().NotBe(login.RefreshToken, "every refresh hands out a new refresh token");
    }

    [Fact]
    public async Task Refresh_SameTokenUsedTwice_SecondCallReturns401()
    {
        // Arrange: the first refresh replaces the token, so it must not work again.
        await SeedUserAsync(OwnerEmail);
        var login = await LoginAsync(Client, OwnerEmail);
        var first = await Client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(login.RefreshToken));
        first.StatusCode.Should().Be(HttpStatusCode.OK);

        // Act
        var second = await Client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(login.RefreshToken));

        // Assert
        second.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await ReadProblemAsync(second)).Title.Should().Be("Refresh failed");
    }

    [Fact]
    public async Task Refresh_AfterTokenExpired_Returns401()
    {
        // Arrange: refresh tokens live 7 days (Jwt:RefreshTokenLifetime). The app reads "now"
        // from IClock, so moving the FAKE clock 8 days forward expires the token
        // without the test waiting 8 real days.
        await SeedUserAsync(OwnerEmail);
        var login = await LoginAsync(Client, OwnerEmail);
        Factory.Clock.Advance(TimeSpan.FromDays(8));

        // Act
        var response = await Client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(login.RefreshToken));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Refresh_MissingToken_Returns400ValidationProblem()
    {
        // Act
        var response = await Client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(null));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadProblemAsync(response)).Errors.Should().ContainKey("refresh_token");
    }

    // ---------- POST /api/auth/logout ----------

    [Fact]
    public async Task Logout_Returns204_AndTheRefreshTokenStopsWorking()
    {
        // Arrange
        await SeedUserAsync(OwnerEmail);
        var login = await LoginAsync(Client, OwnerEmail);

        // Act
        var logout = await Client.PostAsJsonAsync("/api/auth/logout", new RefreshRequest(login.RefreshToken));
        var refresh = await Client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(login.RefreshToken));

        // Assert
        logout.StatusCode.Should().Be(HttpStatusCode.NoContent);
        refresh.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
