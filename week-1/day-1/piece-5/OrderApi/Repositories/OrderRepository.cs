using Microsoft.EntityFrameworkCore;
using OrderApi.Data;
using OrderApi.Models;

namespace OrderApi.Repositories;

public class OrderRepository : IOrderRepository
{
    private readonly ApplicationDbContext _db;
    private readonly ILogger<OrderRepository> _logger;

    public OrderRepository(ApplicationDbContext db, ILogger<OrderRepository> logger)
    {
        _db = db;
        _logger = logger;
    }

    public Task<Customer?> GetCustomerAsync(int customerId, CancellationToken cancellationToken)
    {
        return _db.Customers
            .FirstOrDefaultAsync(c => c.Id == customerId, cancellationToken);
    }

    public Task<List<Product>> GetProductsAsync(
        IReadOnlyCollection<int> productIds, CancellationToken cancellationToken)
    {
        return _db.Products
            .Where(p => productIds.Contains(p.Id))
            .ToListAsync(cancellationToken);
    }

    public Task<Coupon?> GetCouponByCodeAsync(string code, CancellationToken cancellationToken)
    {
        var normalizedCode = code.Trim().ToLower();

        return _db.Coupons
            .FirstOrDefaultAsync(c => c.Code.ToLower() == normalizedCode, cancellationToken);
    }

    public Task<Order?> GetOrderAsync(int orderId, CancellationToken cancellationToken)
    {
        return _db.Orders
            .AsNoTracking()
            .Include(o => o.OrderItems)
            .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);
    }

    public async Task AddOrderAsync(Order order, CancellationToken cancellationToken)
    {
        _db.Orders.Add(order);

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex)
        {
            // Narrow catch: only database-update failures. We add context to the log
            // and then RETHROW with `throw;` (keeps the original stack trace).
            // The legacy code had `catch { }` here and still told the client "success".
            _logger.LogError(ex,
                "Saving order for customer {CustomerId} failed", order.CustomerId);
            throw;
        }
    }
}
