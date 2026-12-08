using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Extensions;
using QuotesApi.Repositories;
using QuotesApi.Time;
using QuotesApi.Validation;

namespace QuotesApi.Tests;

/// <summary>
/// Builds the app's real DI registrations (AddInfrastructure) and checks that
/// each service really gets the lifetime we chose.
/// No database is opened: creating a DbContext object does not connect to SQLite.
/// </summary>
public class ServiceLifetimeTests
{
    private static IServiceCollection CreateServices()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Quotes"] = "Data Source=:memory:"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging(); // QuoteRepository needs ILogger<QuoteRepository>
        services.AddInfrastructure(configuration);
        return services;
    }

    // Same checks the app turns on in Program.cs.
    private static ServiceProvider BuildProvider(IServiceCollection services) =>
        services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });

    [Fact]
    public void Clock_is_a_singleton_shared_by_every_request()
    {
        using var provider = BuildProvider(CreateServices());
        using var request1 = provider.CreateScope();
        using var request2 = provider.CreateScope();

        var clockA = request1.ServiceProvider.GetRequiredService<IClock>();
        var clockB = request2.ServiceProvider.GetRequiredService<IClock>();

        Assert.IsType<SystemClock>(clockA);
        Assert.Same(clockA, clockB);
    }

    [Fact]
    public void Repository_is_scoped_one_per_request()
    {
        using var provider = BuildProvider(CreateServices());
        using var request1 = provider.CreateScope();
        using var request2 = provider.CreateScope();

        var first = request1.ServiceProvider.GetRequiredService<IQuoteRepository>();
        var sameRequest = request1.ServiceProvider.GetRequiredService<IQuoteRepository>();
        var otherRequest = request2.ServiceProvider.GetRequiredService<IQuoteRepository>();

        Assert.Same(first, sameRequest);    // same request -> same instance
        Assert.NotSame(first, otherRequest); // different request -> new instance
    }

    [Fact]
    public void Validator_is_transient_new_instance_every_time()
    {
        using var provider = BuildProvider(CreateServices());
        using var request = provider.CreateScope();

        var first = request.ServiceProvider.GetRequiredService<ICreateQuoteValidator>();
        var second = request.ServiceProvider.GetRequiredService<ICreateQuoteValidator>();

        Assert.NotSame(first, second); // even inside the same request
    }

    [Fact]
    public void Singleton_that_depends_on_a_scoped_repository_is_refused_at_startup()
    {
        // The bug from the lesson: a singleton holding a scoped service would keep the
        // first request's DbContext forever. With ValidateScopes + ValidateOnBuild,
        // the container refuses to build instead of letting it happen silently.
        var services = CreateServices();
        services.AddSingleton<BadQuoteCache>();

        Assert.Throws<AggregateException>(() => BuildProvider(services));
    }

    private sealed class BadQuoteCache
    {
        public BadQuoteCache(IQuoteRepository repository) { }
    }
}
