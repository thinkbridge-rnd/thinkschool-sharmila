using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using QuotesApi.Auth;
using QuotesApi.Data;

namespace QuotesApi.Tests;

/// <summary>
/// Day 4 piece 2: DevUserSeeder creates a user with a known password. That is fine on a
/// developer machine and a security hole anywhere else, so the "only in Development" and
/// "only when both settings are set" checks need tests. Each test calls the seeder directly
/// on a fresh test database (from AuthTestApp), with the environment and settings it chooses.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class DevUserSeederTests
{
    private const string SeedEmail = "seed.user@example.com";

    // Test-only password for a user that exists only in the temporary test database.
    private const string SeedPassword = "seed-user-test-password";

    private readonly SqlServerFixture _sqlServer;

    public DevUserSeederTests(SqlServerFixture sqlServer)
    {
        _sqlServer = sqlServer;
    }

    [Fact]
    public async Task Creates_the_user_once_in_Development_with_a_BCrypt_hash()
    {
        await using var app = new AuthTestApp(_sqlServer);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
        var development = new TestEnvironment(Environments.Development);

        await DevUserSeeder.SeedAsync(db, Settings(SeedEmail, SeedPassword), development, CancellationToken.None);

        // The app seeds on every start. The second start (here with the email in upper case)
        // must not add a copy or crash on the unique email index.
        await DevUserSeeder.SeedAsync(db, Settings(SeedEmail.ToUpperInvariant(), SeedPassword), development, CancellationToken.None);

        var user = Assert.Single(await db.Users.AsNoTracking().Where(u => u.Email == SeedEmail).ToListAsync());
        Assert.NotEqual(SeedPassword, user.PasswordHash);
        Assert.True(Passwords.Verify(SeedPassword, user.PasswordHash));
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public async Task Does_nothing_outside_Development(string environmentName)
    {
        await using var app = new AuthTestApp(_sqlServer);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();

        await DevUserSeeder.SeedAsync(
            db, Settings(SeedEmail, SeedPassword), new TestEnvironment(environmentName), CancellationToken.None);

        Assert.False(await db.Users.AnyAsync(u => u.Email == SeedEmail));
    }

    // Day 5 piece 7: the deployed API (Production) seeds the smoke-test user only when
    // SeedUser:Enabled is true. Enabled = false is already covered by the test above.
    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public async Task Creates_the_user_outside_Development_only_when_Enabled_is_true(string environmentName)
    {
        await using var app = new AuthTestApp(_sqlServer);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();

        await DevUserSeeder.SeedAsync(
            db, Settings(SeedEmail, SeedPassword, enabled: true), new TestEnvironment(environmentName), CancellationToken.None);

        var user = Assert.Single(await db.Users.AsNoTracking().Where(u => u.Email == SeedEmail).ToListAsync());
        Assert.True(Passwords.Verify(SeedPassword, user.PasswordHash));
    }

    // Enabled = true must not seed a user without an email or a password in Azure either.
    [Theory]
    [InlineData(null, SeedPassword)]
    [InlineData(SeedEmail, "")]
    public async Task Does_nothing_in_Production_when_Enabled_but_email_or_password_is_missing(string? email, string? password)
    {
        await using var app = new AuthTestApp(_sqlServer);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
        var usersBefore = await db.Users.CountAsync();

        await DevUserSeeder.SeedAsync(
            db, Settings(email, password, enabled: true), new TestEnvironment(Environments.Production), CancellationToken.None);

        Assert.Equal(usersBefore, await db.Users.CountAsync());
    }

    [Theory]
    [InlineData(null, SeedPassword)]
    [InlineData("   ", SeedPassword)]
    [InlineData(SeedEmail, null)]
    [InlineData(SeedEmail, "")]
    public async Task Does_nothing_in_Development_when_email_or_password_is_missing(string? email, string? password)
    {
        await using var app = new AuthTestApp(_sqlServer);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
        var usersBefore = await db.Users.CountAsync();

        await DevUserSeeder.SeedAsync(
            db, Settings(email, password), new TestEnvironment(Environments.Development), CancellationToken.None);

        Assert.Equal(usersBefore, await db.Users.CountAsync());
    }

    private static SeedUserOptions Settings(string? email, string? password, bool enabled = false) =>
        new() { Email = email, Password = password, Enabled = enabled };

    /// <summary>Only EnvironmentName matters to the seeder; the rest just has to exist.</summary>
    private sealed class TestEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "QuotesApi";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
