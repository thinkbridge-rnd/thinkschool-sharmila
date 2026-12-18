using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Quotes.Tests.Integration.Infrastructure;
using QuotesApi.Data;
using QuotesApi.Time;

namespace Quotes.Tests.Integration.Tests;

/// <summary>
/// Checks the test setup itself: the EF Core migrations ran on startup, the database is this
/// test's own database in the SQL Server container, the app uses the fake clock, and every
/// test starts with an empty database.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class TestSetupTests : IntegrationTestBase
{
    public TestSetupTests(SqlServerFixture sqlServer) : base(sqlServer) { }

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

        // Act: ask SQL Server itself which tables exist (not EF's model, the real database).
        var tables = await db.Database
            .SqlQueryRaw<string>(
                "SELECT TABLE_NAME AS Value FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_TYPE = 'BASE TABLE'")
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
    public void App_UsesThisTestsSqlServerDatabaseAndTheFakeClock()
    {
        // Arrange
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();

        // Act
        var used = new SqlConnectionStringBuilder(db.Database.GetDbConnection().ConnectionString);
        var expected = new SqlConnectionStringBuilder(ConnectionString);
        var clock = Factory.Services.GetRequiredService<IClock>();

        // Assert: the app talks to SQL Server, on the container, in this test's own database...
        db.Database.IsSqlServer().Should().BeTrue();
        used.DataSource.Should().Be(expected.DataSource);
        used.InitialCatalog.Should().Be(expected.InitialCatalog).And.StartWith("QuotesTest_");

        // ...and the override in QuotesApiFactory replaced the real clock.
        clock.Should().BeSameAs(Factory.Clock);
    }

    [Fact]
    public async Task EveryTest_StartsWithAnEmptyDatabase()
    {
        // Other tests create users, quotes and collections. Because each test gets its own
        // database on the SQL Server container, none of that data is visible here,
        // whatever order the tests run in.
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();

        (await db.Users.CountAsync()).Should().Be(0);
        (await db.Quotes.IgnoreQueryFilters().CountAsync()).Should().Be(0);
        (await db.Collections.CountAsync()).Should().Be(0);
        (await db.RefreshTokens.CountAsync()).Should().Be(0);
    }
}
