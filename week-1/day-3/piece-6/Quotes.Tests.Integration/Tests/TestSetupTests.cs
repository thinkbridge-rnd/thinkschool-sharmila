using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Quotes.Tests.Integration.Infrastructure;
using QuotesApi.Data;
using QuotesApi.Time;

namespace Quotes.Tests.Integration.Tests;

/// <summary>
/// Checks the test setup itself: the EF Core migrations ran on startup, the database is the
/// in-memory one, the app uses the fake clock, and every test starts with an empty database.
/// </summary>
public class TestSetupTests : IntegrationTestBase
{
    [Fact]
    public async Task Startup_AppliesEveryMigration_NonePending()
    {
        // Arrange: InitializeAsync already started the app, and Program.cs ran MigrateAsync.
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();

        // Act
        var allMigrations = db.Database.GetMigrations().ToList();
        var applied = (await db.Database.GetAppliedMigrationsAsync()).ToList();
        var pending = await db.Database.GetPendingMigrationsAsync();

        // Assert: every migration in the project was applied, in order, and none is left.
        allMigrations.Should().NotBeEmpty();
        applied.Should().Equal(allMigrations);
        pending.Should().BeEmpty();
    }

    [Fact]
    public async Task Startup_MigrationsCreateEveryTable()
    {
        // Arrange
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();

        // Act: ask SQLite itself which tables exist (not EF's model, the real database).
        var tables = await db.Database
            .SqlQueryRaw<string>("SELECT name AS Value FROM sqlite_master WHERE type = 'table'")
            .ToListAsync();

        // Assert
        tables.Should().Contain(new[]
        {
            "__EFMigrationsHistory",
            "Quotes",
            "Collections",
            "CollectionItem",
            "Users",
            "RefreshTokens"
        });
    }

    [Fact]
    public void App_UsesTheInMemoryDatabaseAndTheFakeClock()
    {
        // Arrange
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();

        // Act
        var connectionString = db.Database.GetDbConnection().ConnectionString;
        var clock = Factory.Services.GetRequiredService<IClock>();

        // Assert: the overrides in QuotesApiFactory replaced the real registrations.
        connectionString.Should().Contain(":memory:");
        clock.Should().BeSameAs(Factory.Clock);
    }

    [Fact]
    public async Task EveryTest_StartsWithAnEmptyDatabase()
    {
        // Other tests create users, quotes and collections. Because each test gets its own
        // factory and its own in-memory database, none of that data is visible here,
        // whatever order the tests run in.
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();

        (await db.Users.CountAsync()).Should().Be(0);
        (await db.Quotes.IgnoreQueryFilters().CountAsync()).Should().Be(0);
        (await db.Collections.CountAsync()).Should().Be(0);
        (await db.RefreshTokens.CountAsync()).Should().Be(0);
    }
}
