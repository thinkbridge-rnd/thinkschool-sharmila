using Microsoft.Data.SqlClient;
using Testcontainers.MsSql;

namespace Quotes.Tests.Integration.Infrastructure;

/// <summary>
/// Starts ONE real SQL Server 2022 in Docker before the first test, and removes it after the last one.
///
/// xUnit creates this object once (it is a collection fixture, see SqlServerCollection) and calls
/// InitializeAsync before any test in the collection runs and DisposeAsync after all of them finished.
///
/// Starting SQL Server takes several seconds, so we do it only once. Each test then gets its OWN
/// empty database on this one server (CreateDatabaseConnectionString), so tests never see each
/// other's data and every test seeds exactly the data it needs.
///
/// Needs Docker running. The first run downloads the image (about 1.5 GB, a few minutes);
/// later runs use the downloaded copy.
/// </summary>
public sealed class SqlServerFixture : IAsyncLifetime
{
    // The same major version the app runs on in production: SQL Server 2022.
    // Testcontainers picks a free port on this machine and a strong random "sa" password.
    private readonly MsSqlContainer _container =
        new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();

    public Task InitializeAsync() => _container.StartAsync();

    // Stops the container and deletes it, together with every test database inside it.
    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    /// <summary>
    /// The container's connection string, pointed at a NEW database name that no other test uses.
    /// The database does not exist yet: Program.cs creates it when it applies the migrations.
    /// </summary>
    public string CreateDatabaseConnectionString()
    {
        var builder = new SqlConnectionStringBuilder(_container.GetConnectionString())
        {
            InitialCatalog = $"QuotesTest_{Guid.NewGuid():N}"
        };
        return builder.ConnectionString;
    }

    /// <summary>
    /// Deletes one test's database, so hundreds of tests do not fill the container's disk.
    /// Safe to call when the database was never created (e.g. the app failed to start).
    /// </summary>
    public async Task DropDatabaseAsync(string connectionString)
    {
        var builder = new SqlConnectionStringBuilder(connectionString);
        var database = builder.InitialCatalog;

        // Connect to "master": a database cannot be dropped while we are connected to it.
        builder.InitialCatalog = "master";

        await using var connection = new SqlConnection(builder.ConnectionString);
        await connection.OpenAsync();

        // SINGLE_USER ... ROLLBACK IMMEDIATE closes any connection the app's pool still holds open.
        // QUOTENAME puts [ ] around the name. The name is our own Guid, never user input.
        await using var command = connection.CreateCommand();
        command.CommandText = """
            IF DB_ID(@name) IS NOT NULL
            BEGIN
                DECLARE @sql nvarchar(max) =
                    N'ALTER DATABASE ' + QUOTENAME(@name) + N' SET SINGLE_USER WITH ROLLBACK IMMEDIATE; ' +
                    N'DROP DATABASE ' + QUOTENAME(@name) + N';';
                EXEC (@sql);
            END
            """;
        command.Parameters.AddWithValue("@name", database);
        await command.ExecuteNonQueryAsync();
    }
}

/// <summary>
/// Every test class marked [Collection(SqlServerCollection.Name)] shares the one SqlServerFixture.
/// Tests in one collection run one after another, not in parallel.
/// </summary>
[CollectionDefinition(Name)]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "SQL Server container";
}
