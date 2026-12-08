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

var app = builder.Build();

app.UseMiddleware<ExceptionHandlingMiddleware>();

// Apply pending EF Core migrations so a fresh clone gets the right schema on first run.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
    await db.Database.MigrateAsync();
}

app.MapQuoteEndpoints();
app.MapCollectionEndpoints();

app.Run();
