using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly.CircuitBreaker;
using Polly.Timeout;
using QuotesApi.Auth;
using QuotesApi.Extensions;
using QuotesApi.Resilience;
using Xunit.Abstractions;

namespace Quotes.Tests.Unit.Resilience;

/// <summary>
/// Day 5 piece 6: the "entra-metadata" HttpClient retries, times out, opens its circuit
/// and logs every step. Microsoft is never called: a fake handler takes the place of the network,
/// and each test decides what the "server" answers on each try.
/// These tests really wait for the retry delays and timeouts, so a few of them take several seconds.
/// </summary>
public class EntraMetadataResilienceTests
{
    private const string Url = "https://login.microsoftonline.com/test-tenant/v2.0/.well-known/openid-configuration";

    private readonly ITestOutputHelper _output;

    public EntraMetadataResilienceTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public async Task Two_503s_then_200_is_retried_and_each_retry_is_logged()
    {
        var server = new FakeServer(call => call <= 2 ? Status(HttpStatusCode.ServiceUnavailable) : Status(HttpStatusCode.OK));
        using var app = TestApp.Create(server);

        using var response = await app.Client.GetAsync(Url);

        // Prints the retry log lines in the test output (dotnet test --logger "console;verbosity=detailed").
        foreach (var line in app.Logs.Ours(LogLevel.Warning))
        {
            _output.WriteLine($"WRN {line}");
        }

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        server.Calls.Should().Be(3, "the first try and 2 retries");
        app.Logs.Ours(LogLevel.Warning).Should().HaveCount(2)
            .And.OnlyContain(message => message.Contains("Retry") && message.Contains("503"));
    }

    [Fact]
    public async Task A_404_is_not_transient_so_it_is_not_retried()
    {
        var server = new FakeServer(_ => Status(HttpStatusCode.NotFound));
        using var app = TestApp.Create(server);

        using var response = await app.Client.GetAsync(Url);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        server.Calls.Should().Be(1);
        app.Logs.Ours(LogLevel.Warning).Should().BeEmpty();
    }

    [Fact]
    public async Task Always_503_stops_after_3_retries_and_returns_the_last_failure()
    {
        var server = new FakeServer(_ => Status(HttpStatusCode.ServiceUnavailable));
        using var app = TestApp.Create(server);

        using var response = await app.Client.GetAsync(Url);

        // The failure is not swallowed: the caller gets the real 503.
        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        server.Calls.Should().Be(1 + EntraMetadataResilience.MaxRetryAttempts);
        app.Logs.Ours(LogLevel.Warning).Should().HaveCount(EntraMetadataResilience.MaxRetryAttempts);
    }

    [Fact]
    public async Task Circuit_opens_after_enough_failures_and_then_fails_fast_without_calling_the_server()
    {
        var server = new FakeServer(_ => Status(HttpStatusCode.ServiceUnavailable));
        using var app = TestApp.Create(server);

        // Call 1: 4 failed tries. Not enough calls yet (minimum 5), so the circuit stays closed.
        using (var first = await app.Client.GetAsync(Url))
        {
            first.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        }

        // Call 2: the 5th failed try opens the circuit (100% failures >= 50%).
        // The retry after it is refused by the open circuit.
        var second = () => app.Client.GetAsync(Url);
        await second.Should().ThrowAsync<BrokenCircuitException>();
        server.Calls.Should().Be(5);
        app.Logs.Ours(LogLevel.Error).Should().ContainSingle(message => message.Contains("OPENED"));

        // Call 3: fails at once, the server is not called at all.
        var third = () => app.Client.GetAsync(Url);
        await third.Should().ThrowAsync<BrokenCircuitException>();
        server.Calls.Should().Be(5);
    }

    [Fact]
    public async Task A_hung_try_is_cancelled_by_the_attempt_timeout_and_retried()
    {
        var server = new FakeServer(async (call, cancellationToken) =>
        {
            if (call == 1)
            {
                // Hangs until the attempt timeout cancels it.
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }

            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using var app = TestApp.Create(server);

        using var response = await app.Client.GetAsync(Url);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        server.Calls.Should().Be(2);
        app.Logs.Ours(LogLevel.Warning).Should().Contain(message => message.Contains("took longer than"));
        app.Logs.Ours(LogLevel.Warning).Should().Contain(message => message.Contains("Retry 1 of 3"));
    }

    [Fact]
    public async Task Every_try_hangs_so_the_total_timeout_stops_the_call_after_10_seconds()
    {
        var server = new FakeServer(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using var app = TestApp.Create(server);
        var timer = Stopwatch.StartNew();

        var call = () => app.Client.GetAsync(Url);

        await call.Should().ThrowAsync<TimeoutRejectedException>();
        var elapsed = timer.Elapsed;
        elapsed.Should().BeGreaterThanOrEqualTo(EntraMetadataResilience.TotalTimeout - TimeSpan.FromMilliseconds(200));
        elapsed.Should().BeLessThan(EntraMetadataResilience.TotalTimeout + TimeSpan.FromSeconds(3));
        app.Logs.Ours(LogLevel.Error).Should().ContainSingle(message => message.Contains("total timeout"));
    }

    [Fact]
    public async Task Entra_scheme_downloads_its_metadata_through_the_resilient_client()
    {
        var server = new FakeServer(call => call == 1 ? Status(HttpStatusCode.ServiceUnavailable) : Status(HttpStatusCode.OK));
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Entra:TenantId"] = "11111111-1111-1111-1111-111111111111",
                ["Entra:ClientId"] = "22222222-2222-2222-2222-222222222222",
                ["Entra:Audience"] = "22222222-2222-2222-2222-222222222222"
            })
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(config);
        services.AddLogging();
        services.AddJwtAuthentication(config);
        services.AddHttpClient(EntraMetadataResilience.ClientName)
            .ConfigurePrimaryHttpMessageHandler(() => server);
        using var provider = services.BuildServiceProvider();

        var bearer = provider.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>().Get(AuthSchemes.Entra);

        bearer.MetadataAddress.Should()
            .Be("https://login.microsoftonline.com/11111111-1111-1111-1111-111111111111/v2.0/.well-known/openid-configuration");
        bearer.Backchannel.Should().NotBeNull();

        // The same HttpClient the handler uses for the real download: the first 503 is retried.
        using var response = await bearer.Backchannel!.GetAsync(bearer.MetadataAddress);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        server.Calls.Should().Be(2);
        server.LastRequestUri.Should().Be(new Uri(bearer.MetadataAddress));
    }

    private static Task<HttpResponseMessage> Status(HttpStatusCode statusCode) =>
        Task.FromResult(new HttpResponseMessage(statusCode));

    /// <summary>The "entra-metadata" client from a real DI container, with the fake server behind it.</summary>
    private sealed class TestApp : IDisposable
    {
        private readonly ServiceProvider _provider;

        private TestApp(ServiceProvider provider, ListLoggerProvider logs)
        {
            _provider = provider;
            Logs = logs;
            Client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(EntraMetadataResilience.ClientName);
        }

        public HttpClient Client { get; }

        public ListLoggerProvider Logs { get; }

        public static TestApp Create(FakeServer server)
        {
            var logs = new ListLoggerProvider();
            var services = new ServiceCollection();
            services.AddLogging(logging => logging.AddProvider(logs));
            services.AddEntraMetadataHttpClient();
            // Registered after the real setup, so the fake replaces the real network handler.
            // The resilience handler stays in front of it.
            services.AddHttpClient(EntraMetadataResilience.ClientName)
                .ConfigurePrimaryHttpMessageHandler(() => server);
            return new TestApp(services.BuildServiceProvider(), logs);
        }

        public void Dispose() => _provider.Dispose();
    }

    /// <summary>Stands in for login.microsoftonline.com. Counts the tries.</summary>
    private sealed class FakeServer : HttpMessageHandler
    {
        private readonly Func<int, CancellationToken, Task<HttpResponseMessage>> _respond;
        private int _calls;

        public FakeServer(Func<int, Task<HttpResponseMessage>> respond)
            : this((call, _) => respond(call))
        {
        }

        public FakeServer(Func<int, CancellationToken, Task<HttpResponseMessage>> respond) => _respond = respond;

        public int Calls => Volatile.Read(ref _calls);

        public Uri? LastRequestUri { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequestUri = request.RequestUri;
            var call = Interlocked.Increment(ref _calls);
            return _respond(call, cancellationToken);
        }
    }

    /// <summary>Keeps every log line in memory so a test can check what was logged.</summary>
    private sealed class ListLoggerProvider : ILoggerProvider
    {
        private readonly ConcurrentQueue<(string Category, LogLevel Level, string Message)> _entries = new();

        /// <summary>The lines written by the resilience pipeline at exactly this level.</summary>
        public IReadOnlyList<string> Ours(LogLevel level) =>
            _entries
                .Where(entry => entry.Category == EntraMetadataResilience.LoggerCategory && entry.Level == level)
                .Select(entry => entry.Message)
                .ToList();

        public ILogger CreateLogger(string categoryName) => new ListLogger(this, categoryName);

        public void Dispose()
        {
        }

        private sealed class ListLogger(ListLoggerProvider owner, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter) =>
                owner._entries.Enqueue((category, logLevel, formatter(state, exception)));
        }
    }
}
