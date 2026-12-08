using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using OrderApi.Exceptions;
using OrderApi.Models;
using OrderApi.Services;
using OrderApi.Services.Validation;

namespace OrderApi.Tests;

/// <summary>
/// Tests for the bugs found in the Claude Code review of the Piece 5 rules.
/// Each one fails on the first version of StockAvailableRule.
/// </summary>
public class ReviewFixTests
{
    // Review bug 1: huge quantities overflowed int in StockAvailableRule's Sum,
    // so the caller got an OverflowException (500) instead of a validation error (400).
    [Fact]
    public async Task CreateOrder_WithHugeQuantitiesOnTwoLines_ReturnsValidationErrorNotOverflow()
    {
        var repository = OrderServiceTests.RepositoryWithOneProduct(stock: 10);
        var service = OrderServiceTests.CreateService(repository);
        var request = new CreateOrderRequest
        {
            CustomerId = 1,
            Items =
            [
                new CreateOrderLineRequest { ProductId = 1, Quantity = int.MaxValue },
                new CreateOrderLineRequest { ProductId = 1, Quantity = int.MaxValue }
            ]
        };

        var ex = await Assert.ThrowsAsync<OrderValidationException>(
            () => service.CreateOrderAsync(request, CancellationToken.None));

        Assert.Contains("Quantity must be between 1 and 100", ex.Errors);
    }

    // Review bug 2: an inactive product with low stock got TWO errors
    // ("not available" AND "Not enough stock"). Piece 4 only gave the first one.
    [Fact]
    public async Task CreateOrder_ForInactiveProductWithLowStock_ReportsOnlyNotAvailable()
    {
        var repository = OrderServiceTests.RepositoryWithOneProduct(stock: 1);
        repository.Products[0].IsActive = false;
        var service = OrderServiceTests.CreateService(repository);

        var ex = await Assert.ThrowsAsync<OrderValidationException>(
            () => service.CreateOrderAsync(OrderServiceTests.OrderFor(quantity: 5), CancellationToken.None));

        var onlyError = Assert.Single(ex.Errors);
        Assert.Equal("Laptop is not available", onlyError);
    }

    // Review follow-up: a product with an invalid price (<= 0) and low stock also got
    // a second "Not enough stock" error. ValidLines now skips it.
    [Fact]
    public async Task CreateOrder_ForZeroPricedProductWithLowStock_ReportsOnlyInvalidPrice()
    {
        var repository = OrderServiceTests.RepositoryWithOneProduct(stock: 1);
        repository.Products[0].Price = 0m;
        var service = OrderServiceTests.CreateService(repository);

        var ex = await Assert.ThrowsAsync<OrderValidationException>(
            () => service.CreateOrderAsync(OrderServiceTests.OrderFor(quantity: 5), CancellationToken.None));

        var onlyError = Assert.Single(ex.Errors);
        Assert.Equal("Laptop has an invalid price", onlyError);
    }

    // Review follow-up: OrderService relies on ProductAvailableRule. Without it, an unknown
    // product id must fail with a clear InvalidOperationException, not a KeyNotFoundException.
    [Fact]
    public async Task CreateOrder_WithoutProductAvailableRule_ThrowsClearInvalidOperation()
    {
        var repository = OrderServiceTests.RepositoryWithOneProduct(stock: 10);
        var rulesWithoutProductRule = new ServiceCollection().AddOrderRules().BuildServiceProvider()
            .GetServices<IOrderRule>()
            .Where(rule => rule is not ProductAvailableRule)
            .ToList();
        var service = new OrderService(repository, rulesWithoutProductRule, NullLogger<OrderService>.Instance);
        var request = new CreateOrderRequest
        {
            CustomerId = 1,
            Items = [new CreateOrderLineRequest { ProductId = 999, Quantity = 1 }]
        };

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CreateOrderAsync(request, CancellationToken.None));

        Assert.Contains(nameof(ProductAvailableRule), ex.Message);
        Assert.Empty(repository.SavedOrders);
    }
}
