using System.ComponentModel.DataAnnotations;
using OrderApi.Services;

namespace OrderApi.Models;

/// <summary>Body of POST /api/orders.</summary>
public class CreateOrderRequest
{
    [Range(1, int.MaxValue)]
    public int CustomerId { get; set; }

    [Required, MinLength(1), MaxLength(OrderRules.MaxDistinctItems)]
    public List<CreateOrderLineRequest> Items { get; set; } = [];

    public string? CouponCode { get; set; }
    public string? ShippingMethod { get; set; }
    public string? ShippingAddress { get; set; }
    public string? ShippingCity { get; set; }
    public string? ShippingPostalCode { get; set; }
    public string? PaymentMethod { get; set; }
}

public class CreateOrderLineRequest
{
    [Range(1, int.MaxValue)]
    public int ProductId { get; set; }

    [Range(OrderRules.MinQuantityPerLine, OrderRules.MaxQuantityPerLine)]
    public int Quantity { get; set; }

    public decimal? RequestedPrice { get; set; }
}
