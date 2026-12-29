using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using QuotesApi.Auth;
using QuotesApi.Contracts;
using QuotesApi.Data;
using QuotesApi.Models;
using QuotesApi.Time;

namespace QuotesApi.Tests;

/// <summary>
/// Starts the real app in memory with its own throwaway database on the shared SQL Server
/// container (SqlServerFixture), and a random 256-bit test key.
/// The key is made fresh for every run, so no secret is written in the test code.
/// </summary>
public sealed class AuthTestApp : IAsyncDisposable
{
    public const string Email = "tester@example.com";

    // Test-only password for a user that exists only in the temporary test database.
    public const string Password = "correct horse battery staple";

    private readonly SqlServerFixture _sqlServer;
    private readonly string _connectionString;

    /// <param name="sqlServer">The shared SQL Server container; this app gets its own database on it.</param>
    /// <param name="configure">Optional extra test setup, e.g. FakeEntra.UseIn.</param>
    public AuthTestApp(SqlServerFixture sqlServer, Action<IWebHostBuilder>? configure = null)
    {
        _sqlServer = sqlServer;
        _connectionString = sqlServer.CreateDatabaseConnectionString();

        Factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            UseTestSettings(builder, _connectionString);
            // Every log line the app writes also goes into Logs, so tests can check them.
            builder.ConfigureServices(services => services.AddSingleton<ILoggerProvider>(Logs));
            configure?.Invoke(builder);
        });
    }

    public WebApplicationFactory<Program> Factory { get; }

    public CapturedLogs Logs { get; } = new();

    public static string NewSigningKey() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    /// <summary>Settings every test app needs: its own database, a valid signing key and a fixed token lifetime.</summary>
    /// <param name="connectionString">From SqlServerFixture.CreateDatabaseConnectionString.</param>
    public static void UseTestSettings(IWebHostBuilder builder, string connectionString)
    {
        builder.UseSetting("ConnectionStrings:Quotes", connectionString);
        builder.UseSetting("Jwt:SigningKey", NewSigningKey());

        // Development reads your user-secrets. An empty value turns publishing off,
        // so the tests never send real messages to Azure Service Bus.
        builder.UseSetting("ConnectionStrings:ServiceBus", "");

        // These test apps run as "Development", where appsettings.Development.json sets a 1-hour
        // access token. UseSetting wins over both appsettings files, so the tests always get the
        // 15 minutes they assert, whatever the Development file says.
        builder.UseSetting("Jwt:AccessTokenLifetime", "00:15:00");
    }

    public async Task SeedUserAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
        db.Users.Add(User.Create(Email, Passwords.Hash(Password)));
        await db.SaveChangesAsync();
    }

    public async Task<LoginResponse> LoginAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(Email, Password));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<LoginResponse>())!;
    }

    public static Task<HttpResponseMessage> RefreshAsync(HttpClient client, string refreshToken) =>
        client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(refreshToken));

    public static Task<HttpResponseMessage> LogoutAsync(HttpClient client, string refreshToken) =>
        client.PostAsJsonAsync("/api/auth/logout", new RefreshRequest(refreshToken));

    /// <summary>Reads the stored row for a refresh token (looked up by its hash, like the app does).</summary>
    public async Task<RefreshToken?> FindRefreshTokenRowAsync(string refreshToken)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
        var hash = TokenService.HashRefreshToken(refreshToken);
        return await db.RefreshTokens.AsNoTracking().FirstOrDefaultAsync(t => t.Token == hash);
    }

    /// <summary>Puts a refresh token straight into the database, e.g. one that is already expired.</summary>
    public async Task<string> AddRefreshTokenRowAsync(DateTimeOffset expiresAt)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
        var user = await db.Users.FirstAsync(u => u.Email == Email);

        var token = TokenService.CreateRefreshToken();
        db.RefreshTokens.Add(RefreshToken.Create(TokenService.HashRefreshToken(token), user.Id, expiresAt));
        await db.SaveChangesAsync();
        return token;
    }

    /// <summary>
    /// Makes a token with the app's real key and settings, but with a clock we choose.
    /// A clock in the past gives a token that is already expired.
    /// </summary>
    public string CreateTokenAt(DateTimeOffset issuedAt, int userId = 1)
    {
        var options = Factory.Services.GetRequiredService<IOptionsMonitor<JwtOptions>>();
        var service = new TokenService(options, new FakeClock(issuedAt), NullLogger<TokenService>.Instance);
        return service.CreateAccessToken(UserWithId(userId));
    }

    /// <summary>
    /// A valid token for user {userId}, with the scopes we choose. The user does not have to
    /// exist in the database: the API only reads "sub" from the token. userId 2 is "someone else".
    /// </summary>
    public string CreateToken(int userId = 1, string? scopes = null)
    {
        var options = Factory.Services.GetRequiredService<IOptionsMonitor<JwtOptions>>();
        return new TokenService(options, new SystemClock(), NullLogger<TokenService>.Instance)
            .CreateAccessToken(UserWithId(userId), scopes);
    }

    /// <summary>Makes a token signed with a different key than the one the app trusts.</summary>
    public string CreateTokenWithWrongKey()
    {
        var real = Factory.Services.GetRequiredService<IOptions<JwtOptions>>().Value;
        // "with" copies the record and changes only the key.
        var wrong = new TestOptionsMonitor<JwtOptions>(real with { SigningKey = NewSigningKey() });
        return new TokenService(wrong, new SystemClock(), NullLogger<TokenService>.Instance)
            .CreateAccessToken(UserWithId(1));
    }

    public static void UseBearer(HttpClient client, string token) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    private static User UserWithId(int id)
    {
        var user = User.Create(Email, "not-used");
        typeof(User).GetProperty(nameof(User.Id))!.SetValue(user, id);
        return user;
    }

    public async ValueTask DisposeAsync()
    {
        await Factory.DisposeAsync();
        await _sqlServer.DropDatabaseAsync(_connectionString);
    }
}
