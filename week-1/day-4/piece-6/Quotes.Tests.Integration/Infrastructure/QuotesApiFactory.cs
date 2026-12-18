using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using QuotesApi.Telemetry;
using QuotesApi.Time;

namespace Quotes.Tests.Integration.Infrastructure;

/// <summary>
/// Boots the REAL Quotes API in memory (no port, no network) and changes exactly two things:
/// 1. The connection string: it points at this test's own database inside the SQL Server
///    container (see SqlServerFixture). The app's own AddInfrastructure still registers the
///    DbContext with UseSqlServer, exactly like in production.
/// 2. The clock: a FakeClock instead of SystemClock.
/// Everything else is the real app: routing, middleware, authentication, the authorization
/// policies, validation, ProblemDetails and the EF Core migrations that Program.cs runs on startup.
///
/// Every test creates its OWN factory (see IntegrationTestBase) with its own database name,
/// so every test gets a fresh, empty database and its own HttpClient.
/// </summary>
public sealed class QuotesApiFactory : WebApplicationFactory<Program>
{
    private readonly string _connectionString;

    /// <param name="connectionString">From SqlServerFixture.CreateDatabaseConnectionString.</param>
    public QuotesApiFactory(string connectionString)
    {
        _connectionString = connectionString;
    }

    /// <summary>
    /// The clock the app uses. It is frozen at the moment the test starts (whole seconds),
    /// so a test can assert exact times.
    /// Why "now" and not a fixed date like 2026-01-01? The JWT check inside ASP.NET compares
    /// a token's expiry with the REAL time. A token made by a clock set far in the past would
    /// already be expired, and every authenticated request would get 401.
    /// </summary>
    public FakeClock Clock { get; } =
        new(DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Not "Development": in Development the app reads YOUR user-secrets (including your own
        // connection string) and DevUserSeeder adds a user to the database.
        // Tests must not depend on what is set up on one machine.
        builder.UseEnvironment("Testing");

        // 1. DATABASE: the connection string comes from the container, not from appsettings.json.
        //    Program.cs reads "ConnectionStrings:Quotes", calls UseSqlServer with it, and on
        //    startup MigrateAsync creates this test's database and applies every migration.
        builder.UseSetting("ConnectionStrings:Quotes", _connectionString);

        // The app refuses to start without a signing key. A new random 256-bit key per test run,
        // so no secret is written in the test code.
        builder.UseSetting("Jwt:SigningKey", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));

        // Never Azure in tests: no Key Vault sign-in, no telemetry to the real App Insights,
        // even if an environment variable on this machine sets them.
        builder.UseSetting(AzureMonitorSetup.KeyVaultUriKey, "");
        builder.UseSetting(AzureMonitorSetup.ConnectionStringKey, "");

        // ConfigureTestServices runs AFTER Program.cs registered its services,
        // so here we can remove a real registration and add the test one.
        builder.ConfigureTestServices(services =>
        {
            // 2. CLOCK: remove SystemClock and give the app our FakeClock (same singleton lifetime).
            services.RemoveAll<IClock>();
            services.AddSingleton<IClock>(Clock);
        });
    }
}
