using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace QuotesProxy;

/// <summary>
/// Stops password guessing: one visitor may call POST /api/auth/login only a few times per minute.
/// More calls get 429 Too Many Requests and never reach QuotesAPI.
///
/// It is here and not in QuotesAPI, because the API only sees calls from this proxy. Only the
/// proxy knows the IP address of the visitor.
/// The counters are in memory, which is enough while only one copy of the proxy runs
/// (maxReplicas: 1 in infra/resources.bicep).
/// </summary>
public static class LoginRateLimit
{
    public const string PolicyName = "login";

    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    public static IServiceCollection AddLoginRateLimit(this IServiceCollection services)
    {
        // Azure Container Apps stands in front of this app, so the direct caller is always Azure.
        // Azure ADDS the visitor's real address at the END of X-Forwarded-For. Only that last value
        // is used (ForwardLimit is 1 by default): the values before it can be invented by the visitor.
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor;
            // The address of Azure's own server is not known in advance.
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
        });

        services.AddRateLimiter(limiter =>
        {
            limiter.AddPolicy(PolicyName, context => RateLimitPartition.GetFixedWindowLimiter(
                // Every address has its own counter, so one visitor cannot block the others.
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = context.RequestServices
                        .GetRequiredService<IOptions<ProxyOptions>>().Value.LoginAttemptsPerMinute,
                    Window = Window,
                    QueueLimit = 0
                }));

            limiter.OnRejected = async (rejected, _) =>
            {
                var response = rejected.HttpContext.Response;
                response.Headers.RetryAfter = ((int)Window.TotalSeconds).ToString();
                await Results.Problem(
                    statusCode: StatusCodes.Status429TooManyRequests,
                    title: "Too many sign-in attempts",
                    detail: "Wait one minute and try again.").ExecuteAsync(rejected.HttpContext);
            };
        });

        return services;
    }
}
