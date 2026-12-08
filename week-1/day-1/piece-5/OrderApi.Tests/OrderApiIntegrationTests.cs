using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OrderApi.Data;
using OrderApi.Models;

namespace OrderApi.Tests;

/// <summary>
/// One integration test: the whole app runs in memory (real routing, model binding,
/// DI, EF Core and SQLite) and we call it over HTTP like a real client would.
/// </summary>
public class OrderApiIntegrationTests : IClassFixture<OrderApiFactory>
{
    private readonly OrderApiFactory _factory;

    public OrderApiIntegrationTests(OrderApiFactory factory)
    {
        _factory = factory;
    }

    // Original behaviour: always HTTP 200 with an anonymous `object` (even for failures),
    // so this test fails on the original at the 201 Created assertion.
    [Fact]
    public async Task PostOrder_WithValidOrder_Returns201WithTypedBodyAndSavesEverything()
    {
        // Arrange - seed the test database
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Customers.Add(new Customer
            {
                Id = 1, FirstName = "Test", LastName = "User", Email = "test@example.com", IsActive = true
            });
            db.Products.Add(new Product
            {
                Id = 1, Name = "Book", Price = 10m, StockQuantity = 10, IsActive = true, IsTaxable = true
            });
            await db.SaveChangesAsync();
        }

        var client = _factory.CreateClient();
        var request = new CreateOrderRequest
        {
            CustomerId = 1,
            Items = [new CreateOrderLineRequest { ProductId = 1, Quantity = 2 }]
        };

        // Act
        var response = await client.PostAsJsonAsync("/api/orders", request);

        // Assert - HTTP shape
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(response.Headers.Location);

        var body = await response.Content.ReadFromJsonAsync<OrderResponse>();
        Assert.NotNull(body);
        Assert.True(body.OrderId > 0);
        Assert.Equal(20m, body.SubTotal);
        Assert.Equal(1.65m, body.Tax);        // 20 * 8.25%
        Assert.Equal(9.99m, body.Shipping);   // under 75 -> standard shipping
        Assert.Equal(31.64m, body.Total);

        // Assert - order, stock and customer were all saved together
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(1, db.Orders.Count());
            Assert.Equal(8, db.Products.Single(p => p.Id == 1).StockQuantity);
            Assert.Equal(1, db.Customers.Single(c => c.Id == 1).OrderCount);
        }
    }
}

/// <summary>
/// Starts the real Program.cs, but points it at a brand-new SQLite file for every test run,
/// so tests never touch orders.db and never trip over data left by a previous run.
/// </summary>
public class OrderApiFactory : WebApplicationFactory<Program>
{
    private readonly string _databasePath =
        Path.Combine(Path.GetTempPath(), $"orderapi-tests-{Guid.NewGuid():N}.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = $"Data Source={_databasePath}"
            });
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        // SQLite keeps pooled connections open; close them so the file can be deleted.
        SqliteConnection.ClearAllPools();
        File.Delete(_databasePath);
    }
}
