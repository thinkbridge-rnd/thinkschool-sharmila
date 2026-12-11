using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using QuotesApi.Data;
using QuotesApi.Health;

namespace Quotes.Tests.Unit.Health;

/// <summary>
/// Unit test for DatabaseHealthCheck when the database cannot be reached.
/// The "database can be reached" case is covered by HealthEndpointTests in
/// Quotes.Tests.Integration, which runs against a real SQL Server container.
/// </summary>
public class DatabaseHealthCheckTests
{
    [Fact]
    public async Task CheckHealthAsync_DatabaseCannotBeReached_ReturnsUnhealthy()
    {
        // Arrange: port 1 on this machine has no SQL Server, and a 1 second timeout keeps the test fast.
        var options = new DbContextOptionsBuilder<QuotesDbContext>()
            .UseSqlServer("Server=127.0.0.1,1;Database=NoSuchDb;User Id=sa;Password=x;Connect Timeout=1;TrustServerCertificate=True")
            .Options;
        await using var db = new QuotesDbContext(options);
        var check = new DatabaseHealthCheck(db);
        var context = new HealthCheckContext
        {
            Registration = new HealthCheckRegistration("database", check, HealthStatus.Unhealthy, tags: null)
        };

        // Act
        var result = await check.CheckHealthAsync(context);

        // Assert
        result.Status.Should().Be(HealthStatus.Unhealthy);
        result.Description.Should().Be("The database cannot be reached.");
    }
}
