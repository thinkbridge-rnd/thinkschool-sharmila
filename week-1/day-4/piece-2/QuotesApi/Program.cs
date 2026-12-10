using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using QuotesApi.Auth;
using QuotesApi.Data;
using QuotesApi.Extensions;
using QuotesApi.Middleware;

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

app.UseMiddleware<ExceptionHandlingMiddleware>();

// Who is calling? (reads and checks the "Authorization: Bearer <token>" header)
app.UseAuthentication();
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
