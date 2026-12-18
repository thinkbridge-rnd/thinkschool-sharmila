using System.Diagnostics;
using Azure.Monitor.OpenTelemetry.AspNetCore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using OpenTelemetry.Logs;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using QuotesApi.Auth;
using QuotesApi.Data;
using QuotesApi.Extensions;
using QuotesApi.Middleware;
using QuotesApi.Telemetry;
using Serilog;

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

// LOGGING: the normal .NET logging pipeline is the hub. Every ILogger line goes to each provider:
// - Serilog:       the console output (levels and format from the "Serilog" section of appsettings.json)
// - OpenTelemetry: App Insights (added by UseAzureMonitor below, only when App Insights is configured)
// - CapturedLogs:  only in the tests
// Day 4 piece 6: before, Serilog REPLACED this pipeline and forwarded lines to the other providers
// (writeToProviders). Lines written during a request never reached App Insights that way, so
// Serilog is now one provider next to the others.
// ClearProviders removes the default console logger, otherwise every line would be printed twice.
builder.Logging.ClearProviders();
// The pipeline lets every level through; each provider then applies its own levels:
// Serilog its "Serilog:MinimumLevel" settings, OpenTelemetry the "Logging:OpenTelemetry" settings.
builder.Logging.SetMinimumLevel(LogLevel.Trace);
builder.Logging.AddSerilog(
    new LoggerConfiguration()
        .ReadFrom.Configuration(builder.Configuration)
        .Enrich.FromLogContext()
        .CreateLogger(),
    // Each app owns its OWN Serilog logger (never the shared static Log.Logger) and disposes it
    // when it stops. Many test apps start and stop in one process, so they must not share one.
    dispose: true);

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

    // Scopes = the TraceId and UserId that the middleware below adds to every line of a request.
    // With IncludeScopes they become columns in customDimensions (customDimensions.UserId).
    builder.Services.Configure<OpenTelemetryLoggerOptions>(options => options.IncludeScopes = true);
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
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddJwtAuthentication(builder.Configuration);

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

var app = builder.Build();

// CORRELATION: every log line written during one request gets the same TraceId,
// so all lines of one request can be found together even when many requests run at once.
// The TraceId is the OpenTelemetry one (Activity.Current), so the same id can be pasted into
// Jaeger / the Aspire dashboard to open the trace of the request that wrote the log line.
// (context.TraceIdentifier, used before, is ASP.NET Core's own connection-based id,
// which no tracing tool knows about.) The fallback is only for the rare case of no Activity.
// It runs first, so the error logs from ExceptionHandlingMiddleware get the TraceId too.
// async/await keeps the scope open until the whole rest of the pipeline has finished.
// A logging scope reaches EVERY provider: Serilog shows TraceId in the console line,
// App Insights stores it in customDimensions, the tests see it in CapturedLogs.
var requestLogger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("QuotesApi.RequestContext");

app.Use(async (context, next) =>
{
    var traceId = Activity.Current?.TraceId.ToString() ?? context.TraceIdentifier;
    using (requestLogger.BeginScope(new Dictionary<string, object?> { ["TraceId"] = traceId }))
    {
        await next(context);
    }
});

app.UseMiddleware<ExceptionHandlingMiddleware>();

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
    using (requestLogger.BeginScope(new Dictionary<string, object?> { ["UserId"] = userId }))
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
    await DevUserSeeder.SeedAsync(db, app.Configuration, app.Environment, app.Lifetime.ApplicationStopping);
}

app.MapAuthEndpoints();
app.MapQuoteEndpoints();
app.MapCollectionEndpoints();

// RunAsync instead of Run: Run() blocks the thread until the app stops (like .Wait()).
await app.RunAsync();

// Lets the test project start the real app with WebApplicationFactory<Program>.
public partial class Program { }
