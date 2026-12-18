using Microsoft.Extensions.Diagnostics.HealthChecks;
using QuotesApi.Data;

namespace QuotesApi.Health;

/// <summary>
/// Part of GET /health: checks that the app can open a connection to its SQL Server database.
///
/// A plain "the process is running" check would also answer 200 when the container cannot
/// reach the database at all (wrong connection string, SQL Server stopped). This check makes
/// /health answer 503 Unhealthy in that case, so a 200 really means "the API can serve data".
///
/// The health check service creates a new DI scope for every run, so the scoped
/// QuotesDbContext can be injected here like in any repository.
/// </summary>
public class DatabaseHealthCheck : IHealthCheck
{
    private readonly QuotesDbContext _db;

    public DatabaseHealthCheck(QuotesDbContext db)
    {
        _db = db;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        // CanConnectAsync returns false (it does not throw) when the server cannot be reached.
        var canConnect = await _db.Database.CanConnectAsync(cancellationToken);

        return canConnect
            ? HealthCheckResult.Healthy("The database can be reached.")
            : new HealthCheckResult(context.Registration.FailureStatus, "The database cannot be reached.");
    }
}
