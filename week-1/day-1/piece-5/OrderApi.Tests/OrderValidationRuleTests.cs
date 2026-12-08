using OrderApi.Exceptions;
using OrderApi.Models;

namespace OrderApi.Tests;

/// <summary>
/// Piece 5, Round 2 (Copilot): each test starts from a "// Test:" comment.
/// They go through OrderService (not model binding), so the [Range] attribute on the
/// request does NOT protect us here - only the IOrderRule classes do.
/// </summary>
public class OrderValidationRuleTests
{
    // Test: validation rejects orders with negative quantity
    [Fact]
    public async Task CreateOrder_WithNegativeQuantity_RejectsOrder()
    {
        var repository = OrderServiceTests.RepositoryWithOneProduct(stock: 10);
        var service = OrderServiceTests.CreateService(repository);

        var ex = await Assert.ThrowsAsync<OrderValidationException>(
            () => service.CreateOrderAsync(OrderServiceTests.OrderFor(quantity: -3), CancellationToken.None));

        Assert.Contains("Quantity must be between 1 and 100", ex.Errors);
        Assert.Empty(repository.SavedOrders);
        Assert.Equal(10, repository.Products[0].StockQuantity); // stock must not go UP
    }
    // Test: validation rejects orders where the same product on two lines exceeds stock together
    [Fact]
    public async Task CreateOrder_WithSameProductOnTwoLinesExceedingStock_RejectsOrder()
    {
        var repository = OrderServiceTests.RepositoryWithOneProduct(stock: 5);
        var service = OrderServiceTests.CreateService(repository);
        var request = new CreateOrderRequest
        {
            CustomerId = 1,
            Items =
            [
                new CreateOrderLineRequest { ProductId = 1, Quantity = 3 },
                new CreateOrderLineRequest { ProductId = 1, Quantity = 3 }
            ]
        };

        var ex = await Assert.ThrowsAsync<OrderValidationException>(
            () => service.CreateOrderAsync(request, CancellationToken.None));

        Assert.Contains("Not enough stock for Laptop", ex.Errors);
        Assert.Empty(repository.SavedOrders);
    }

    // Test: validation rejects orders from an inactive customer and still reports the other errors
    [Fact]
    public async Task CreateOrder_FromInactiveCustomerWithZeroQuantity_ReportsBothErrors()
    {
        var repository = OrderServiceTests.RepositoryWithOneProduct(stock: 10);
        repository.Customer!.IsActive = false;
        var service = OrderServiceTests.CreateService(repository);

        var ex = await Assert.ThrowsAsync<OrderValidationException>(
            () => service.CreateOrderAsync(OrderServiceTests.OrderFor(quantity: 0), CancellationToken.None));

        Assert.Contains("Customer account is inactive", ex.Errors);
        Assert.Contains("Quantity must be between 1 and 100", ex.Errors);
        Assert.Empty(repository.SavedOrders);
    }
}
