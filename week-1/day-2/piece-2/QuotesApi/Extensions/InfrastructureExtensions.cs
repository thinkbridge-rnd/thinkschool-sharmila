using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.Repositories;
using QuotesApi.Time;
using QuotesApi.Validation;

namespace QuotesApi.Extensions;

public static class InfrastructureExtensions
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Quotes")
            ?? throw new InvalidOperationException(
                "Connection string 'Quotes' is missing from configuration.");

        // SINGLETON - one instance for the whole life of the app.
        // SystemClock has no state, so every request can safely share the same object.
        services.AddSingleton<IClock, SystemClock>();

        // SCOPED - one instance per HTTP request.
        // AddDbContext registers QuotesDbContext as scoped. The DbContext tracks the
        // entities it loaded, so it must never be shared between requests.
        // The repositories hold that DbContext, so they must be scoped too
        // (never singleton - a singleton would keep the first request's DbContext forever).
        services.AddDbContext<QuotesDbContext>(options =>
            options.UseSqlite(connectionString));
        services.AddScoped<IQuoteRepository, QuoteRepository>();
        services.AddScoped<ICollectionRepository, CollectionRepository>();

        // TRANSIENT - a new instance every time it is resolved.
        // The validator is stateless and cheap to create, so a fresh one each time is fine.
        services.AddTransient<ICreateQuoteValidator, CreateQuoteValidator>();

        return services;
    }
}
