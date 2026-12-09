using Microsoft.EntityFrameworkCore;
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

var app = builder.Build();

app.UseMiddleware<ExceptionHandlingMiddleware>();

// Who is calling? (reads and checks the "Authorization: Bearer <token>" header)
app.UseAuthentication();
// Are they allowed? (enforces .RequireAuthorization() on the endpoints)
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
