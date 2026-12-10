using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using QuotesApi.Data;
using QuotesApi.Time;

namespace Quotes.Tests.Integration.Infrastructure;

/// <summary>
/// Boots the REAL Quotes API in memory (no port, no network) and changes exactly two things:
/// 1. The database: an in-memory SQLite database that only this factory can see.
/// 2. The clock: a FakeClock instead of SystemClock.
/// Everything else is the real app: routing, middleware, authentication, the authorization
/// policies, validation, ProblemDetails and the EF Core migrations that Program.cs runs on startup.
///
/// Every test creates its OWN factory (see IntegrationTestBase), so every test gets a fresh,
/// empty database and its own HttpClient. Nothing is shared between tests.
/// </summary>
public sealed class QuotesApiFactory : WebApplicationFactory<Program>
{
    // An in-memory SQLite database lives only as long as its connection is open.
    // We open ONE connection here and keep it open until the factory is disposed, so every
    // DbContext the app creates (one per request) sees the same database.
    // When the connection closes, the database is gone: nothing is left on disk.
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public QuotesApiFactory()
    {
        _connection.Open();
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
        // Not "Development": in Development the app reads YOUR user-secrets and DevUserSeeder
        // adds a user to the database. Tests must not depend on what is set up on one machine.
        builder.UseEnvironment("Testing");

        // The app refuses to start without a signing key. A new random 256-bit key per test run,
        // so no secret is written in the test code.
        builder.UseSetting("Jwt:SigningKey", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));

        // ConfigureTestServices runs AFTER Program.cs registered its services,
        // so here we can remove the real registrations and add the test ones.
        builder.ConfigureTestServices(services =>
        {
            // 1. DATABASE: remove the real "UseSqlite(quotes.db)" setup...
            //    - DbContextOptions<QuotesDbContext> is the finished options object.
            //    - IDbContextOptionsConfiguration<QuotesDbContext> holds the options => options.UseSqlite(...)
            //      code from AddInfrastructure. If we left it, the real database setup would still run.
            services.RemoveAll<DbContextOptions<QuotesDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<QuotesDbContext>>();

            // ...and register the DbContext again, this time on our open in-memory connection.
            services.AddDbContext<QuotesDbContext>(options => options.UseSqlite(_connection));

            // 2. CLOCK: remove SystemClock and give the app our FakeClock (same singleton lifetime).
            services.RemoveAll<IClock>();
            services.AddSingleton<IClock>(Clock);
        });
    }

    // WebApplicationFactory.DisposeAsync also calls this method.
    protected override void Dispose(bool disposing)
    {
        // Stop the app first, then close the connection (which deletes the in-memory database).
        base.Dispose(disposing);

        if (disposing)
            _connection.Dispose();
    }
}
