using System.Diagnostics;
using Azure.Monitor.OpenTelemetry.AspNetCore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Options;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using QuotesApi.Auth;
using QuotesApi.Caching;
using QuotesApi.Data;
using QuotesApi.Extensions;
using QuotesApi.Health;
using QuotesApi.Messaging;
using QuotesApi.Middleware;
using QuotesApi.Telemetry;
using Serilog;
using Serilog.Context;

var builder = WebApplication.CreateBuilder(args);

// Check DI lifetimes on every startup, not only in Development:
// - ValidateScopes: a singleton that depends on a scoped service (e.g. the DbContext) throws.
// - ValidateOnBuild: every registration is checked when the app starts, so a missing
//   or wrong registration fails immediately instead of on the first request that needs it.
builder.Host.UseDefaultServiceProvider(options =>
{
    options.ValidateScopes = true;
    options.ValidateOnBuild = true;
});

// LOGGING: Serilog instead of the default .NET logger.
// ClearProviders removes the default console logger, otherwise every line would be printed twice.
builder.Logging.ClearProviders();
builder.Services.AddSerilog(
    (services, loggerConfiguration) => loggerConfiguration
        // Levels and the console sink come from the "Serilog" section of appsettings.json
        // (and appsettings.Development.json in Development).
        .ReadFrom.Configuration(builder.Configuration)
        .ReadFrom.Services(services)
        // Adds every property pushed with LogContext.PushProperty (e.g. TraceId below) to each log line.
        .Enrich.FromLogContext(),
    // Each app gets its OWN Serilog logger instead of replacing the shared static Log.Logger.
    // The app never uses Log.Logger directly, so nothing changes when it runs normally.
    // It matters in the tests: many test apps start and stop in one process, and with a shared
    // static logger a log line could end up in another test app's CapturedLogs (a flaky failure).
    preserveStaticLogger: true,
    // Also send each log line to any other ILoggerProvider registered in DI.
    // The tests register one (CapturedLogs) to check that the security event is logged.
    // UseAzureMonitor (below) registers one too: that is how the Serilog lines reach App Insights,
    // with every property (TraceId, UserId, QuoteId, ...) as a column in customDimensions.
    writeToProviders: true);

// PRODUCTION TELEMETRY (Day 4 piece 6): read Key Vault first, so the App Insights connection
// string from the vault is part of builder.Configuration before anything reads it.
// See AzureMonitorSetup for where each value comes from. Nothing happens when no vault is set.
builder.Configuration.AddKeyVaultIfConfigured(builder.Configuration);
var appInsightsConnectionString = AzureMonitorSetup.GetConnectionString(builder.Configuration);
var useAzureMonitor = appInsightsConnectionString is not null;

// TRACING: OpenTelemetry records every request as a trace, made of nested spans.
// - AddAspNetCoreInstrumentation:        one span per incoming HTTP request (the parent span)
// - AddEntityFrameworkCoreInstrumentation: one child span per database query EF Core runs
// - AddHttpClientInstrumentation:        one child span per outgoing HttpClient call
//                                        (e.g. the Entra ID metadata download when an Entra token is checked)
// - AddSource:                           our own custom spans (see QuotesTelemetry and the login endpoint)
// - AddOtlpExporter:                     sends the spans over OTLP to http://localhost:4317 by default,
//                                        where Jaeger or the Aspire dashboard shows them.
//                                        The address can be changed with the OTEL_EXPORTER_OTLP_ENDPOINT
//                                        environment variable. If nothing listens there, the spans are dropped
//                                        and the API keeps working normally.
var openTelemetry = builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService(QuotesTelemetry.ServiceName));

if (useAzureMonitor)
{
    // The assignment names "Microsoft.Azure.Monitor.OpenTelemetry.AspNetCore" + AddAzureMonitor().
    // The real NuGet package is Azure.Monitor.OpenTelemetry.AspNetCore (no "Microsoft." prefix),
    // and the method it provides is UseAzureMonitor(). It is the same Azure Monitor OpenTelemetry Distro.
    // UseAzureMonitor exports all three signals to App Insights:
    // - traces  -> the "requests" and "dependencies" tables
    // - logs    -> the "traces" table (every ILogger / Serilog line, with its properties in customDimensions)
    // - metrics -> request duration, request count, etc.
    // It ALREADY adds the ASP.NET Core, HttpClient and SqlClient instrumentation,
    // so those two are not added again below (they would be registered twice).
    openTelemetry.UseAzureMonitor(options => options.ConnectionString = appInsightsConnectionString);
}

openTelemetry.WithTracing(tracing =>
{
    if (!useAzureMonitor)
    {
        tracing
            .AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation();
    }

    tracing
        .AddEntityFrameworkCoreInstrumentation()
        .AddSource(QuotesTelemetry.SourceName)
        // Kept in both cases: local dashboards are still useful while developing.
        .AddOtlpExporter();
});

builder.Services.AddProblemDetails();

// HEALTH (Day 5 piece 2): GET /health answers "Healthy" (200) or "Unhealthy" (503).
// It is used to check that the container started from "dotnet publish /t:PublishContainer"
// really runs this app. The "database" check opens a connection to SQL Server, so a 200 also
// means the container can reach the database, not only that the process is running.
builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("database");

// CONFIGURATION (Day 4 piece 7): every section the app reads has its own typed class.
// Where the values come from, highest priority first (WebApplication.CreateBuilder sets this up):
//   1. environment variables       e.g. Jwt__AccessTokenLifetime=00:05:00 ("__" stands for ":")
//   2. user-secrets                 Development only: Jwt:SigningKey, ConnectionStrings:Quotes, SeedUser:*
//   3. appsettings.{Environment}.json
//   4. appsettings.json             the defaults
// Key Vault (added above when KeyVault:VaultUri is set) is added last, so its secrets win over all of these.
// Jwt and Entra are bound in AddJwtAuthentication, with validation at startup.
// SeedUser (Day 5 piece 7): in Azure it comes from environment variables (SeedUser__Email,
// SeedUser__Password, SeedUser__Enabled), so the smoke test has a user to log in with.
builder.Services.Configure<SeedUserOptions>(builder.Configuration.GetSection(SeedUserOptions.SectionName));

builder.Services.AddInfrastructure(builder.Configuration);

// CACHING: HybridCache looks in the app's memory first, then in Redis, then in the database.
// It is used for the quote list (GetQuotesHandler). When many requests miss at the same time,
// only one of them loads from the database and the others wait for its result.
// Without a Redis address (for example in the tests), only memory is used.
var redisConnectionString = builder.Configuration.GetConnectionString("Redis");
if (!string.IsNullOrWhiteSpace(redisConnectionString))
{
    builder.Services.AddStackExchangeRedisCache(options => options.Configuration = redisConnectionString);
}

builder.Services.AddHybridCache(options =>
    options.DefaultEntryOptions = new HybridCacheEntryOptions
    {
        Expiration = TimeSpan.FromMinutes(5),           // total time, used for Redis
        LocalCacheExpiration = TimeSpan.FromMinutes(1)  // time in the app's memory
    });
builder.Services.AddSingleton<QuoteCacheStats>();

builder.Services.AddJwtAuthentication(builder.Configuration);

// CQRS-lite (Week 2 day 6 piece 1): MediatR finds every IRequestHandler in this project
// (Features/Quotes/Commands and Features/Quotes/Queries) and registers it in DI.
// An endpoint then only calls ISender.Send(command or query); MediatR runs the matching handler.
builder.Services.AddMediatR(cfg => cfg.RegisterServicesFromAssemblyContaining<Program>());

// MESSAGING: POST /api/quotes saves the quote and an outbox message together.
// OutboxRelay then sends the message to a Service Bus topic, so a crash cannot lose it.
builder.Services.AddQuoteMessaging(builder.Configuration);

// AUTHORIZATION: "can they do this?" (authentication above only answers "who are they?").
// Endpoints ask for these policies by name; the rules live only here.
builder.Services.AddAuthorization(options =>
{
    // Create quotes: signed in, and the token has the quotes.write scope.
    // Not RequireClaim("scope", "quotes.write"): the scope claim holds ALL scopes in one
    // space-separated string ("quotes.read quotes.write"), and Entra names the claim "scp".
    // QuoteScopes.Has splits the string and reads both claim names.
    options.AddPolicy(Policies.CanEditQuotes, policy => policy
        .RequireAuthenticatedUser()
        .RequireAssertion(context => QuoteScopes.Has(context.User, QuoteScopes.Write)));

    // Delete a quote: the same scope check, PLUS "it must be your own quote".
    // The second rule needs the database, so it is a custom requirement with its own handler.
    options.AddPolicy(Policies.CanDeleteOwnQuotes, policy => policy
        .RequireAuthenticatedUser()
        .RequireAssertion(context => QuoteScopes.Has(context.User, QuoteScopes.Write))
        .AddRequirements(new QuoteOwnerRequirement()));

    // Change a collection (create it, add a quote, remove a quote): signed in + quotes.write.
    options.AddPolicy(Policies.CanEditCollections, policy => policy
        .RequireAuthenticatedUser()
        .RequireAssertion(context => QuoteScopes.Has(context.User, QuoteScopes.Write)));
});

// SCOPED: the handler uses IQuoteRepository, which holds the scoped DbContext.
// ASP.NET creates the handler from DI for each request, so constructor injection just works.
builder.Services.AddScoped<IAuthorizationHandler, QuoteOwnerHandler>();

builder.Services.AddCors(options =>
{
    options.AddPolicy("AngularDev", policy =>
        policy.WithOrigins("http://localhost:4200")
              .AllowAnyHeader()
              .AllowAnyMethod());
});
var app = builder.Build();

// CORRELATION: every log line written during one request gets the same TraceId,
// so all lines of one request can be found together even when many requests run at once.
// The TraceId is the OpenTelemetry one (Activity.Current), so the same id can be pasted into
// Jaeger / the Aspire dashboard to open the trace of the request that wrote the log line.
// (context.TraceIdentifier, used before, is ASP.NET Core's own connection-based id,
// which no tracing tool knows about.) The fallback is only for the rare case of no Activity.
// It runs first, so the error logs from ExceptionHandlingMiddleware get the TraceId too.
// async/await keeps the property pushed until the whole rest of the pipeline has finished.
app.Use(async (context, next) =>
{
    var traceId = Activity.Current?.TraceId.ToString() ?? context.TraceIdentifier;
    using (LogContext.PushProperty("TraceId", traceId))
    {
        await next(context);
    }
});

app.UseMiddleware<ExceptionHandlingMiddleware>();

 // Must run before authentication: the browser's preflight (OPTIONS) request carries no token,
// and it must get the CORS headers instead of a 401.
app.UseCors("AngularDev");
// Does the call come from our proxy? Only checked when ProxyAuth:Required is true (in Azure).
// Before UseAuthentication: a call that did not come through the proxy is refused at once.
app.UseMiddleware<ProxyTokenMiddleware>();
// Who is calling? (reads and checks the "Authorization: Bearer <token>" header)
app.UseAuthentication();

// WHO MADE THIS REQUEST: after UseAuthentication, context.User is known.
// - Every log line of the request gets a "UserId" property. In App Insights it is in
//   customDimensions.UserId, so this KQL finds everything one user did:
//   traces | where customDimensions.UserId == "local:1"
// - The request span gets a "UserId" tag too (customDimensions.UserId in the "requests" table).
// The value is the same key the app stores as a quote's owner ("local:{id}" or "entra:{oid}"),
// never an email or a name. Anonymous requests get no UserId.
app.Use(async (context, next) =>
{
    var userId = UserKey.From(context.User);
    if (userId is null)
    {
        await next(context);
        return;
    }

    Activity.Current?.SetTag("UserId", userId);
    using (LogContext.PushProperty("UserId", userId))
    {
        await next(context);
    }
});

// Are they allowed? (checks the policy named in .RequireAuthorization("...") on each endpoint)
app.UseAuthorization();

// Apply pending EF Core migrations so a fresh clone gets the right schema on first run.
// There is no HTTP request here, so the token comes from the app itself:
// ApplicationStopping fires if someone presses Ctrl+C while the migration is running.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
    await db.Database.MigrateAsync(app.Lifetime.ApplicationStopping);
    var seedUser = scope.ServiceProvider.GetRequiredService<IOptions<SeedUserOptions>>().Value;
    await DevUserSeeder.SeedAsync(db, seedUser, app.Environment, app.Lifetime.ApplicationStopping);
}

app.MapAuthEndpoints();
app.MapQuoteEndpoints();
app.MapCollectionEndpoints();
app.MapAuthorEndpoints();   // Slow endpoint for the performance exercise (N+1 + missing index).

// Hit rate and database loads of the quote list. Only for measuring, so only in Development.
if (app.Environment.IsDevelopment())
{
    app.MapGet("/cache-stats", (QuoteCacheStats stats) => stats.Read());
}

// No RequireAuthorization: a health probe (curl, Docker, Azure Container Apps) sends no token.
// The response is only the overall status text, no error details or connection strings.
app.MapHealthChecks("/health");

// RunAsync instead of Run: Run() blocks the thread until the app stops (like .Wait()).
await app.RunAsync();

// Lets the test project start the real app with WebApplicationFactory<Program>.
public partial class Program { }
