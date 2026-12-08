using Microsoft.EntityFrameworkCore;
using OrderApi.Data;
using OrderApi.Repositories;
using OrderApi.Services;
using OrderApi.Services.Validation;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();

// Unhandled exceptions become a standard RFC 7807 "problem details" 500 response
// (and are logged by the framework) instead of being swallowed.
builder.Services.AddProblemDetails();

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("DefaultConnection")));

// Dependency injection: Controller -> IOrderService -> IOrderRepository -> DbContext
// Scoped = one instance per HTTP request (same lifetime as the DbContext).
builder.Services.AddScoped<IOrderRepository, OrderRepository>();
builder.Services.AddScoped<IOrderService, OrderService>();

// Order validation rules (Strategy pattern) - OrderService receives all of them.
builder.Services.AddOrderRules();

builder.Services.AddOpenApi();

var app = builder.Build();

app.UseExceptionHandler();

// Creates the SQLite database + tables on first run (fine for a training project;
// a real app would use EF migrations).
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    await db.Database.EnsureCreatedAsync();
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();
app.UseAuthorization();
app.MapControllers();

app.Run();

// Makes the auto-generated Program class visible to WebApplicationFactory<Program> in the tests.
public partial class Program { }
