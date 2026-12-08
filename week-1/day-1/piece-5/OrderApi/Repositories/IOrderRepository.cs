using OrderApi.Models;

namespace OrderApi.Repositories;

/// <summary>
/// The only place that knows about EF Core / the database.
/// The service talks to this interface, so unit tests can pass in a fake.
/// </summary>
public interface IOrderRepository
{
    Task<Customer?> GetCustomerAsync(int customerId, CancellationToken cancellationToken);

    /// <summary>Loads all requested products in ONE query (no query per loop iteration).</summary>
    Task<List<Product>> GetProductsAsync(IReadOnlyCollection<int> productIds, CancellationToken cancellationToken);

    /// <summary>Case-insensitive lookup, same as the legacy code.</summary>
    Task<Coupon?> GetCouponByCodeAsync(string code, CancellationToken cancellationToken);

    Task<Order?> GetOrderAsync(int orderId, CancellationToken cancellationToken);

    /// <summary>
    /// Adds the order and saves it together with every other tracked change
    /// (stock, customer stats, coupon usage) in a single SaveChangesAsync call.
    /// One SaveChanges = one database transaction: all of it is saved, or none of it.
    /// </summary>
    Task AddOrderAsync(Order order, CancellationToken cancellationToken);
}
