using OrderApi.Models;

namespace OrderApi.Services;

public interface IOrderService
{
    /// <summary>
    /// Validates, prices and saves a new order.
    /// Throws <see cref="Exceptions.OrderValidationException"/> when a business rule is broken.
    /// </summary>
    Task<OrderResponse> CreateOrderAsync(CreateOrderRequest request, CancellationToken cancellationToken);

    Task<OrderResponse?> GetOrderAsync(int orderId, CancellationToken cancellationToken);
}
