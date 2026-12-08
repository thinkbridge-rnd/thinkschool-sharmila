using OrderApi.Models;
using OrderApi.Repositories;

namespace OrderApi.Tests;

/// <summary>
/// Hand-written stand-in for the real repository, so unit tests run without a database.
/// Possible only because the service depends on the IOrderRepository interface.
/// </summary>
public class FakeOrderRepository : IOrderRepository
{
    public Customer? Customer { get; set; }
    public List<Product> Products { get; set; } = [];
    public Coupon? Coupon { get; set; }

    /// <summary>Set this to make AddOrderAsync fail, like a real database error would.</summary>
    public Exception? SaveException { get; set; }

    public List<Order> SavedOrders { get; } = [];

    public Task<Customer?> GetCustomerAsync(int customerId, CancellationToken cancellationToken)
        => Task.FromResult(Customer?.Id == customerId ? Customer : null);

    public Task<List<Product>> GetProductsAsync(IReadOnlyCollection<int> productIds, CancellationToken cancellationToken)
        => Task.FromResult(Products.Where(p => productIds.Contains(p.Id)).ToList());

    public Task<Coupon?> GetCouponByCodeAsync(string code, CancellationToken cancellationToken)
        => Task.FromResult(Coupon);

    public Task<Order?> GetOrderAsync(int orderId, CancellationToken cancellationToken)
        => Task.FromResult(SavedOrders.FirstOrDefault(o => o.Id == orderId));

    public Task AddOrderAsync(Order order, CancellationToken cancellationToken)
    {
        if (SaveException is not null)
        {
            throw SaveException;
        }

        order.Id = SavedOrders.Count + 1;
        SavedOrders.Add(order);
        return Task.CompletedTask;
    }
}
