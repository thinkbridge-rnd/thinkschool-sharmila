using System.Threading.RateLimiting;
using Microsoft.Extensions.Http.Resilience;
using Polly;

namespace QuotesApi.Resilience;

/// <summary>
/// Day 5 piece 6: Polly resilience for the only HTTP call this API makes to another service.
///
/// WHICH CALL: when an Entra ID token arrives, the JwtBearer handler (Entra scheme) downloads
///   https://login.microsoftonline.com/{tenant}/v2.0/.well-known/openid-configuration
/// and the public signing keys listed there. Without them no Entra token can be checked.
/// The handler keeps them in memory and downloads them again from time to time (for example
/// when Microsoft rotates its keys), so this call is rare, but every Entra user depends on it.
///
/// WHAT CAN GO WRONG: a short network error, a 5xx / 429 / 408 from Microsoft, or a call
/// that hangs. Before this piece, one failed download meant 401 for the Entra user, and a hung
/// download kept the request waiting for up to 60 seconds (the default backchannel timeout).
///
/// THE PIPELINE (Microsoft.Extensions.Http.Resilience, which is built on Polly v8).
/// The strategy added FIRST is the OUTERMOST one, so a request goes through them in this order:
///   1. Bulkhead        10     at most 10 calls run at the same time. An extra call is refused at
///                             once with RateLimiterRejectedException, it does not wait. So a slow
///                             Microsoft can never hold more than 10 of our calls.
///   2. Total timeout   10 s   the whole call, all retries and waits included, never takes longer.
///   3. Retry           3x     exponential backoff with jitter (about 0.5 s, 1 s, 2 s, randomised
///                             so many servers do not retry at the same moment).
///                             Only transient failures are retried: network errors, timeouts,
///                             5xx, 408 and 429. A 404 or 401 is returned at once.
///                             Only safe methods such as GET are retried. A POST, PUT, PATCH or
///                             DELETE is sent once, because repeating it could do the work twice.
///   4. Circuit breaker        opens when 50% or more of the calls in the last 30 s failed
///                             (and there were at least 5 calls). While it is open, calls fail at
///                             once with BrokenCircuitException for 30 s instead of waiting on a
///                             service that is down. Then one trial call is let through (half-open):
///                             if it works the circuit closes, if it fails the circuit opens again.
///   5. Attempt timeout 3 s    one single try. A hung try is cancelled and retried, so a hang does
///                             not use up the whole 10 s budget.
/// (The assignment example adds the timeout last, after the circuit breaker. Added there, it is a
/// per-try timeout, not a total one. That is why there is a total timeout first AND a per-try
/// timeout last.)
///
/// LOGGING: every refused call (bulkhead), every retry, every timeout and every circuit state
/// change is logged (category "QuotesApi.Resilience"). If all tries fail, the last error is NOT hidden: the exception or the
/// failed response goes back to the JwtBearer handler, which logs it and answers 401.
/// </summary>
public static class EntraMetadataResilience
{
    /// <summary>Name of the HttpClient, used with IHttpClientFactory.CreateClient.</summary>
    public const string ClientName = "entra-metadata";

    /// <summary>Name of the resilience pipeline (shows up in Polly's own telemetry).</summary>
    public const string PipelineName = "default";

    /// <summary>Category of the log lines written by this pipeline.</summary>
    public const string LoggerCategory = "QuotesApi.Resilience";

    /// <summary>
    /// Bulkhead: how many calls may run at the same time. This call is rare, so 10 is more than
    /// enough on a normal day. The limit only matters when Microsoft is slow and calls pile up.
    /// </summary>
    public const int MaxConcurrentCalls = 10;

    public static readonly TimeSpan TotalTimeout = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan AttemptTimeout = TimeSpan.FromSeconds(3);

    public const int MaxRetryAttempts = 3;
    public static readonly TimeSpan RetryBaseDelay = TimeSpan.FromMilliseconds(500);

    public const double FailureRatio = 0.5;
    public static readonly TimeSpan SamplingDuration = TimeSpan.FromSeconds(30);
    /// <summary>
    /// Polly's default is 100 calls, which this rare call would never reach, so the circuit would
    /// never open. 5 means: at least 5 tries (retries count too) in 30 s before the ratio counts.
    /// </summary>
    public const int MinimumThroughput = 5;
    public static readonly TimeSpan BreakDuration = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Registers the named HttpClient "entra-metadata" with the resilience pipeline.
    /// AuthExtensions gives this client to the Entra JwtBearer scheme as its Backchannel.
    /// </summary>
    public static IServiceCollection AddEntraMetadataHttpClient(this IServiceCollection services)
    {
        services.AddHttpClient(ClientName, client =>
            {
                // Same limit the JwtBearer handler uses for its own default client (10 MB).
                client.MaxResponseContentBufferSize = 10 * 1024 * 1024;
            })
            // The JwtBearer options keep this HttpClient for the whole life of the app.
            // A long-lived HttpClient would never see DNS changes, so the connections are
            // renewed every 5 minutes instead, and the factory never has to replace the handler.
            .UseSocketsHttpHandler((handler, _) => handler.PooledConnectionLifetime = TimeSpan.FromMinutes(5))
            .SetHandlerLifetime(Timeout.InfiniteTimeSpan)
            .AddResilienceHandler(PipelineName, (pipeline, context) =>
            {
                var logger = context.ServiceProvider
                    .GetRequiredService<ILoggerFactory>()
                    .CreateLogger(LoggerCategory);

                // 1. Bulkhead (outermost): limits how many calls run at the same time.
                pipeline.AddRateLimiter(new HttpRateLimiterStrategyOptions
                {
                    Name = "Bulkhead",
                    DefaultRateLimiterOptions = new ConcurrencyLimiterOptions
                    {
                        PermitLimit = MaxConcurrentCalls,
                        // No waiting line: an extra call is refused at once.
                        QueueLimit = 0
                    },
                    OnRejected = _ =>
                    {
                        logger.LogWarning(
                            "HTTP call from {Client} refused by the bulkhead: {MaxConcurrentCalls} calls are already running",
                            ClientName, MaxConcurrentCalls);
                        return ValueTask.CompletedTask;
                    }
                });

                // 2. Total timeout.
                pipeline.AddTimeout(new HttpTimeoutStrategyOptions
                {
                    Name = "TotalTimeout",
                    Timeout = TotalTimeout,
                    OnTimeout = args =>
                    {
                        logger.LogError(
                            "HTTP call from {Client} gave up after the total timeout of {Timeout}",
                            ClientName, args.Timeout);
                        return ValueTask.CompletedTask;
                    }
                });

                // 3. Retry with exponential backoff and jitter.
                var retry = new HttpRetryStrategyOptions
                {
                    MaxRetryAttempts = MaxRetryAttempts,
                    BackoffType = DelayBackoffType.Exponential,
                    UseJitter = true,
                    Delay = RetryBaseDelay,
                    // ShouldHandle is left at the default: transient HTTP failures only.
                    OnRetry = args =>
                    {
                        // AttemptNumber starts at 0 for the first retry.
                        logger.LogWarning(
                            args.Outcome.Exception,
                            "HTTP call from {Client} failed ({Reason}). Retry {RetryNumber} of {MaxRetries} in {RetryDelay}",
                            ClientName,
                            DescribeFailure(args.Outcome),
                            args.AttemptNumber + 1,
                            MaxRetryAttempts,
                            args.RetryDelay);
                        return ValueTask.CompletedTask;
                    }
                };
                // Idempotent only: POST, PUT, PATCH and DELETE are never retried.
                retry.DisableForUnsafeHttpMethods();
                pipeline.AddRetry(retry);

                // 4. Circuit breaker.
                pipeline.AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
                {
                    FailureRatio = FailureRatio,
                    SamplingDuration = SamplingDuration,
                    MinimumThroughput = MinimumThroughput,
                    BreakDuration = BreakDuration,
                    OnOpened = args =>
                    {
                        logger.LogError(
                            args.Outcome.Exception,
                            "Circuit for {Client} OPENED after {Reason}. Calls fail at once for {BreakDuration}",
                            ClientName,
                            DescribeFailure(args.Outcome),
                            args.BreakDuration);
                        return ValueTask.CompletedTask;
                    },
                    OnHalfOpened = _ =>
                    {
                        logger.LogInformation(
                            "Circuit for {Client} is HALF-OPEN: the next call is a trial call", ClientName);
                        return ValueTask.CompletedTask;
                    },
                    OnClosed = _ =>
                    {
                        logger.LogInformation(
                            "Circuit for {Client} CLOSED: calls go through normally again", ClientName);
                        return ValueTask.CompletedTask;
                    }
                });

                // 5. Timeout for one single try (innermost).
                pipeline.AddTimeout(new HttpTimeoutStrategyOptions
                {
                    Name = "AttemptTimeout",
                    Timeout = AttemptTimeout,
                    OnTimeout = args =>
                    {
                        logger.LogWarning(
                            "HTTP call from {Client}: one try took longer than {Timeout} and was cancelled",
                            ClientName, args.Timeout);
                        return ValueTask.CompletedTask;
                    }
                });
            });

        return services;
    }

    /// <summary>Short text for a log line: the status code, or the exception type.</summary>
    private static string DescribeFailure(Outcome<HttpResponseMessage> outcome) =>
        outcome.Exception is { } exception
            ? exception.GetType().Name
            : $"HTTP {(int?)outcome.Result?.StatusCode} {outcome.Result?.StatusCode}";
}
