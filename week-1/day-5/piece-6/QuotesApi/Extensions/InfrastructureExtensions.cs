using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.Repositories;
using QuotesApi.Time;

namespace QuotesApi.Extensions;

public static class InfrastructureExtensions
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Quotes")
            ?? throw new InvalidOperationException(
                "Connection string 'Quotes' is missing from configuration. " +
                "Set it in user-secrets: dotnet user-secrets set \"ConnectionStrings:Quotes\" \"<your SQL Server connection string>\"");

        // SINGLETON - one instance for the whole life of the app.
        // SystemClock has no state, so every request can safely share the same object.
        services.AddSingleton<IClock, SystemClock>();

        // SCOPED - one instance per HTTP request.
        // AddDbContext registers QuotesDbContext as scoped. The DbContext tracks the
        // entities it loaded, so it must never be shared between requests.
        // The repositories hold that DbContext, so they must be scoped too
        // (never singleton - a singleton would keep the first request's DbContext forever).
        // SQL Server: the same database engine in production, on a developer machine and in
        // the integration tests (Testcontainers), so a test can catch SQL-Server-only behaviour.
        services.AddDbContext<QuotesDbContext>(options =>
            options.UseSqlServer(connectionString));
        services.AddScoped<IQuoteRepository, QuoteRepository>();
        services.AddScoped<ICollectionRepository, CollectionRepository>();

        return services;
    }
}
