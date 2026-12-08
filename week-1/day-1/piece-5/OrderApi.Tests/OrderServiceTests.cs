using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using OrderApi.Exceptions;
using OrderApi.Models;
using OrderApi.Services;
using OrderApi.Services.Validation;

namespace OrderApi.Tests;

/// <summary>
/// Three unit tests. Each one pins down a bug that the ORIGINAL OrderController.cs had,
/// so each would fail against the original code and passes against the refactor.
/// </summary>
public class OrderServiceTests
{
    // Same rule list as Program.cs (OrderRuleRegistration), so a new rule is tested automatically.
    private static readonly IReadOnlyList<IOrderRule> Rules =
        new ServiceCollection().AddOrderRules().BuildServiceProvider().GetServices<IOrderRule>().ToList();

    internal static OrderService CreateService(FakeOrderRepository repository)
        => new(repository, Rules, NullLogger<OrderService>.Instance);

    internal static FakeOrderRepository RepositoryWithOneProduct(int stock) => new()
    {
        Customer = new Customer
        {
            Id = 1, FirstName = "Test", LastName = "User", Email = "test@example.com", IsActive = true
        },
        Products =
        [
            new Product { Id = 1, Name = "Laptop", Price = 100m, StockQuantity = stock, IsActive = true }
        ]
    };

    internal static CreateOrderRequest OrderFor(int quantity) => new()
    {
        CustomerId = 1,
        Items = [new CreateOrderLineRequest { ProductId = 1, Quantity = quantity }]
    };

    // Smell: off-by-one bug.
    // Original: `if (product.StockQuantity < line.Quantity - 1)` -> 4 < 4 is false, so an
    // order for 5 laptops was ACCEPTED with only 4 in stock.
    [Fact]
    public async Task CreateOrder_WhenStockIsOneLessThanQuantity_RejectsOrder()
    {
        var repository = RepositoryWithOneProduct(stock: 4);
        var service = CreateService(repository);

        var ex = await Assert.ThrowsAsync<OrderValidationException>(
            () => service.CreateOrderAsync(OrderFor(quantity: 5), CancellationToken.None));

        Assert.Contains("Not enough stock for Laptop", ex.Errors);
        Assert.Empty(repository.SavedOrders);
    }

    // Smell: null dereference.
    // Original: `var customerId = request.CustomerId;` ran BEFORE `if (request == null)`,
    // so a null request crashed with NullReferenceException and the null check was dead code.
    [Fact]
    public async Task CreateOrder_WhenRequestIsNull_ThrowsArgumentNullException()
    {
        var service = CreateService(RepositoryWithOneProduct(stock: 10));

        await Assert.ThrowsAsync<ArgumentNullException>(
            () => service.CreateOrderAsync(null!, CancellationToken.None));
    }

    // Smell: empty catch blocks.
    // Original: `try { _db.SaveChanges(); } catch { }` swallowed the failure and the
    // action still returned success = true with orderId = 0.
    [Fact]
    public async Task CreateOrder_WhenSavingFails_DoesNotSwallowTheException()
    {
        var repository = RepositoryWithOneProduct(stock: 10);
        repository.SaveException = new DbUpdateException("database is locked");
        var service = CreateService(repository);

        await Assert.ThrowsAsync<DbUpdateException>(
            () => service.CreateOrderAsync(OrderFor(quantity: 2), CancellationToken.None));
    }
}
