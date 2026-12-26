using Azure.Core;
using Azure.Identity;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.Extensions.Options;
using QuotesProxy;

// QuotesProxy stands between the website and QuotesAPI:
//
//   browser (quotes-web)  ->  QuotesProxy  ->  QuotesAPI
//
// Why it exists: QuotesAPI only answers callers with a Managed Identity token. A browser cannot
// have a Managed Identity, an app that runs in Azure can. No client secret is stored anywhere.
var builder = WebApplication.CreateBuilder(args);

// Wrong or missing settings stop the app at startup, not on the first request.
builder.Services.AddOptions<ProxyOptions>()
    .Bind(builder.Configuration.GetSection(ProxyOptions.SectionName))
    .Validate(o => o.IsValid(),
        "Proxy:ApiBaseUrl must be an https address, and Proxy:ApiClientId and " +
        "Proxy:ManagedIdentityClientId must be GUIDs. Proxy:LoginAttemptsPerMinute must be above 0.")
    .ValidateOnStart();

builder.Services.AddProblemDetails();

// Managed Identity ONLY. DefaultAzureCredential would also try a client secret from the
// environment variables, and that is exactly what this app must never use.
builder.Services.AddSingleton<TokenCredential>(services =>
    new ManagedIdentityCredential(ManagedIdentityId.FromUserAssignedClientId(
        services.GetRequiredService<IOptions<ProxyOptions>>().Value.ManagedIdentityClientId)));

builder.Services.AddHttpClient(ApiForwarder.HttpClientName, (services, client) =>
    {
        client.BaseAddress = new Uri(services.GetRequiredService<IOptions<ProxyOptions>>().Value.ApiBaseUrl);
        // Long: after a quiet hour the API and its database both have to wake up first.
        client.Timeout = TimeSpan.FromMinutes(3);
    })
    // Redirects go back to the browser, and cookies of one user are never kept for the next one.
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false });

builder.Services.AddSingleton<ApiForwarder>();

// CORS: the website has another address than this proxy, so the browser first asks if it may call it.
builder.Services.AddCors();
builder.Services.AddOptions<CorsOptions>()
    .Configure<IOptions<ProxyOptions>>((cors, proxy) =>
        cors.AddDefaultPolicy(policy => policy
            .WithOrigins(proxy.Value.AllowedOriginList)
            .WithMethods("GET", "POST", "DELETE")
            .WithHeaders("Authorization", "Content-Type")
            // The browser may remember the answer for 10 minutes instead of asking every time.
            .SetPreflightMaxAge(TimeSpan.FromMinutes(10))));

builder.Services.AddLoginRateLimit();

var app = builder.Build();

// First: from here on, RemoteIpAddress is the visitor and not Azure's own server.
app.UseForwardedHeaders();

// Before the rate limiter, so the website can also read a 429 answer.
app.UseCors();
app.UseRateLimiter();

// Only says that this app runs. It does not wake up the API.
app.MapGet("/health", () => "Healthy");

// Signing in is forwarded like everything else, but only a few times per minute.
app.MapPost("/api/auth/login", (HttpContext context, ApiForwarder forwarder) => forwarder.ForwardAsync(context))
    .RequireRateLimiting(LoginRateLimit.PolicyName);

// Everything under /api goes to QuotesAPI; any other address is a 404 here.
app.Map("/api/{**path}", (HttpContext context, ApiForwarder forwarder) => forwarder.ForwardAsync(context));

await app.RunAsync();

// Lets the test project start the real app with WebApplicationFactory<Program>.
public partial class Program { }
