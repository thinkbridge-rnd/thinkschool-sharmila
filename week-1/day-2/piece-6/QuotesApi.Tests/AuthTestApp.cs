using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using QuotesApi.Auth;
using QuotesApi.Contracts;
using QuotesApi.Data;
using QuotesApi.Models;
using QuotesApi.Time;

namespace QuotesApi.Tests;

/// <summary>
/// Starts the real app in memory with a throwaway database and a random 256-bit test key.
/// The key is made fresh for every run, so no secret is written in the test code.
/// </summary>
public sealed class AuthTestApp : IAsyncDisposable
{
    public const string Email = "tester@example.com";

    // Test-only password for a user that exists only in the temporary test database.
    public const string Password = "correct horse battery staple";

    private readonly string _dbPath =
        Path.Combine(Path.GetTempPath(), $"quotes-auth-test-{Guid.NewGuid()}.db");

    public AuthTestApp()
    {
        Factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            UseTestSettings(builder, _dbPath));
    }

    public WebApplicationFactory<Program> Factory { get; }

    public static string NewSigningKey() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    /// <summary>Settings every test app needs: its own database file and a valid signing key.</summary>
    public static void UseTestSettings(IWebHostBuilder builder, string dbPath)
    {
        builder.UseSetting("ConnectionStrings:Quotes", $"Data Source={dbPath};Pooling=False");
        builder.UseSetting("Jwt:SigningKey", NewSigningKey());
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

    /// <summary>
    /// Makes a token with the app's real key and settings, but with a clock we choose.
    /// A clock in the past gives a token that is already expired.
    /// </summary>
    public string CreateTokenAt(DateTimeOffset issuedAt, int userId = 1)
    {
        var options = Factory.Services.GetRequiredService<IOptions<JwtOptions>>();
        var service = new TokenService(options, new FakeClock(issuedAt));
        return service.CreateAccessToken(UserWithId(userId));
    }

    /// <summary>Makes a token signed with a different key than the one the app trusts.</summary>
    public string CreateTokenWithWrongKey()
    {
        var real = Factory.Services.GetRequiredService<IOptions<JwtOptions>>().Value;
        var wrong = Options.Create(new JwtOptions
        {
            Issuer = real.Issuer,
            Audience = real.Audience,
            AccessTokenMinutes = real.AccessTokenMinutes,
            SigningKey = NewSigningKey()
        });
        return new TokenService(wrong, new SystemClock()).CreateAccessToken(UserWithId(1));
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
        try { File.Delete(_dbPath); } catch (IOException) { /* temp file, not important */ }
    }
}
