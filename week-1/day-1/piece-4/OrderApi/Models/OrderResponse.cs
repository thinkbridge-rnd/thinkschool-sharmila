namespace OrderApi.Models;

/// <summary>
/// The typed shape the API returns - replaces the legacy anonymous `object`.
/// We return this DTO, not the EF entity, so database-only fields
/// (like InternalNote) are never sent to the client by accident.
/// </summary>
public record OrderResponse(
    int OrderId,
    int CustomerId,
    string CustomerName,
    string Status,
    string PaymentMessage,
    IReadOnlyList<OrderLineResponse> Items,
    int ItemCount,
    decimal SubTotal,
    decimal Tax,
    decimal Shipping,
    decimal Discount,
    decimal Total,
    DateTime CreatedAt,
    IReadOnlyList<string> Warnings);

public record OrderLineResponse(
    int ProductId,
    string ProductName,
    int Quantity,
    decimal UnitPrice,
    decimal LineTotal);
