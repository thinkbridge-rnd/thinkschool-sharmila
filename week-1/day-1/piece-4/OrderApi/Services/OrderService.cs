using OrderApi.Exceptions;
using OrderApi.Models;
using OrderApi.Repositories;

namespace OrderApi.Services;

/// <summary>
/// All the business rules that used to live inside the legacy controller action.
/// It knows nothing about HTTP (no status codes) and nothing about EF Core
/// (it only talks to IOrderRepository), so it can be unit-tested with a fake repository.
///
/// Pricing rules are kept the SAME as the legacy code on purpose - a refactor changes
/// structure, not behaviour. Only the bugs were fixed (see REFACTOR_NOTES.md).
/// </summary>
public class OrderService : IOrderService
{
    private readonly IOrderRepository _repository;
    private readonly ILogger<OrderService> _logger;

    public OrderService(IOrderRepository repository, ILogger<OrderService> logger)
    {
        _repository = repository;
        _logger = logger;
    }

    public async Task<OrderResponse> CreateOrderAsync(
        CreateOrderRequest request, CancellationToken cancellationToken)
    {
        // Legacy bug fix: the old code read request.CustomerId BEFORE checking request for null.
        ArgumentNullException.ThrowIfNull(request);

        var errors = new List<string>();
        var warnings = new List<string>();

        // ---- 1. Customer + basic request checks ---------------------------------------
        var customer = await _repository.GetCustomerAsync(request.CustomerId, cancellationToken);
        ValidateCustomer(customer, errors);
        ValidateItemList(request.Items, errors);
        ThrowIfAny(errors);

        // customer can't be null here (ValidateCustomer added an error otherwise) - the `!` tells the compiler.
        var validCustomer = customer!;

        // ---- 2. Products: ONE query for all lines (legacy did one query per line) ------
        var productIds = request.Items.Where(l => l is not null).Select(l => l.ProductId).Distinct().ToList();
        var products = (await _repository.GetProductsAsync(productIds, cancellationToken))
            .ToDictionary(p => p.Id);

        // ---- 3. Build order lines -----------------------------------------------------
        var orderItems = new List<OrderItem>();
        decimal subTotal = 0, tax = 0, discount = 0;
        var hasBackOrder = false;

        foreach (var line in request.Items)
        {
            if (!TryGetValidProduct(line, products, errors, out var product))
            {
                continue;
            }

            // Legacy bug fix (off-by-one): old check was `StockQuantity < line.Quantity - 1`,
            // which let an order for 5 go through when only 4 were in stock.
            if (product.StockQuantity < line.Quantity)
            {
                if (!product.AllowBackOrder)
                {
                    errors.Add($"Not enough stock for {product.Name}");
                    continue;
                }

                hasBackOrder = true;
                warnings.Add($"{product.Name} may ship later.");
            }

            var unitPrice = ResolveUnitPrice(line, product, validCustomer, warnings);
            var lineTotal = unitPrice * line.Quantity;

            subTotal += lineTotal;
            discount += BulkDiscountFor(line.Quantity, lineTotal);
            if (product.IsTaxable)
            {
                tax += lineTotal * OrderRules.TaxRate;
            }

            // Same as legacy: stock goes down by the ordered quantity (it may go negative
            // for back-ordered products, which records the backlog).
            product.StockQuantity -= line.Quantity;

            orderItems.Add(new OrderItem
            {
                ProductId = product.Id,
                ProductName = product.Name,
                Quantity = line.Quantity,
                UnitPrice = unitPrice,
                LineTotal = lineTotal
            });
        }

        ThrowIfAny(errors);

        // ---- 4. Discounts, shipping, total --------------------------------------------
        var appliedCoupon = await ApplyCouponAsync(request.CouponCode, subTotal, warnings, cancellationToken);
        if (appliedCoupon is not null)
        {
            discount += CouponDiscount(appliedCoupon, subTotal);
        }

        if (validCustomer.IsVip && subTotal > OrderRules.VipThreshold)
        {
            discount += subTotal * OrderRules.VipDiscountRate;
        }

        var shipping = CalculateShipping(subTotal, hasBackOrder, request.ShippingMethod);
        var total = Math.Max(0, subTotal + tax + shipping - discount);

        // ---- 5. Build the order -------------------------------------------------------
        var order = new Order
        {
            CustomerId = validCustomer.Id,
            CreatedAt = DateTime.UtcNow,
            Status = hasBackOrder ? OrderStatus.BackOrder : OrderStatus.Pending,
            SubTotal = subTotal,
            TaxAmount = tax,
            ShippingAmount = shipping,
            DiscountAmount = discount,
            TotalAmount = total,
            ItemCount = orderItems.Sum(i => i.Quantity),
            CouponCode = appliedCoupon?.Code,
            CustomerEmail = validCustomer.Email,
            CustomerName = $"{validCustomer.FirstName} {validCustomer.LastName}",
            ShippingAddress = request.ShippingAddress ?? string.Empty,
            ShippingCity = request.ShippingCity ?? string.Empty,
            ShippingPostalCode = request.ShippingPostalCode ?? string.Empty,
            PaymentMethod = request.PaymentMethod ?? string.Empty,
            InternalNote = string.Join('\n', warnings),
            OrderItems = orderItems
        };

        ApplyPayment(order);

        // Legacy saved the coupon, the order, the stock and the customer in FOUR separate
        // SaveChanges calls (each wrapped in an empty catch). Now everything is changed
        // in memory first and saved once by the repository - all or nothing.
        if (appliedCoupon is not null)
        {
            appliedCoupon.UsageCount++;
        }
        validCustomer.LastOrderDate = DateTime.UtcNow;
        validCustomer.OrderCount++;

        await _repository.AddOrderAsync(order, cancellationToken);

        _logger.LogInformation(
            "Created order {OrderId} for customer {CustomerId}, total {Total}",
            order.Id, order.CustomerId, order.TotalAmount);

        return ToResponse(order, warnings);
    }

    public async Task<OrderResponse?> GetOrderAsync(int orderId, CancellationToken cancellationToken)
    {
        var order = await _repository.GetOrderAsync(orderId, cancellationToken);
        if (order is null)
        {
            return null;
        }

        var warnings = order.InternalNote.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        return ToResponse(order, warnings);
    }

    // ===================================================================================
    // Small private helpers - each one does one job and has a name that says what it is.
    // ===================================================================================

    private static void ValidateCustomer(Customer? customer, List<string> errors)
    {
        if (customer is null)
        {
            errors.Add("Customer was not found");
            return;
        }

        if (!customer.IsActive)
        {
            errors.Add("Customer account is inactive");
        }

        if (customer.CreditHold)
        {
            errors.Add("Customer is on credit hold");
        }
    }

    private static void ValidateItemList(List<CreateOrderLineRequest>? items, List<string> errors)
    {
        if (items is null || items.Count == 0)
        {
            errors.Add("Add at least one product");
        }
        else if (items.Count > OrderRules.MaxDistinctItems)
        {
            errors.Add($"Orders cannot contain more than {OrderRules.MaxDistinctItems} different items");
        }
    }

    private static bool TryGetValidProduct(
        CreateOrderLineRequest? line,
        Dictionary<int, Product> products,
        List<string> errors,
        out Product product)
    {
        product = null!;

        if (line is null)
        {
            errors.Add("An order line is invalid");
            return false;
        }

        if (line.Quantity < OrderRules.MinQuantityPerLine || line.Quantity > OrderRules.MaxQuantityPerLine)
        {
            errors.Add($"Quantity must be between {OrderRules.MinQuantityPerLine} and {OrderRules.MaxQuantityPerLine}");
            return false;
        }

        if (!products.TryGetValue(line.ProductId, out var found))
        {
            errors.Add($"Product {line.ProductId} was not found");
            return false;
        }

        if (found.IsDeleted || !found.IsActive)
        {
            errors.Add($"{found.Name} is not available");
            return false;
        }

        if (found.Price <= 0)
        {
            errors.Add($"{found.Name} has an invalid price");
            return false;
        }

        product = found;
        return true;
    }

    private static decimal ResolveUnitPrice(
        CreateOrderLineRequest line, Product product, Customer customer, List<string> warnings)
    {
        if (line.RequestedPrice is not > 0)
        {
            return product.Price;
        }

        if (customer.IsPriceOverrideAllowed)
        {
            return line.RequestedPrice.Value;
        }

        if (line.RequestedPrice.Value != product.Price)
        {
            warnings.Add($"Submitted price ignored for {product.Name}.");
        }

        return product.Price;
    }

    private static decimal BulkDiscountFor(int quantity, decimal lineTotal)
    {
        if (quantity >= OrderRules.LargeBulkQuantity)
        {
            return lineTotal * OrderRules.LargeBulkDiscountRate;
        }

        if (quantity >= OrderRules.SmallBulkQuantity)
        {
            return lineTotal * OrderRules.SmallBulkDiscountRate;
        }

        return 0;
    }

    /// <summary>Returns the coupon if it can be used, otherwise adds a warning and returns null.</summary>
    private async Task<Coupon?> ApplyCouponAsync(
        string? couponCode, decimal subTotal, List<string> warnings, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(couponCode))
        {
            return null;
        }

        var coupon = await _repository.GetCouponByCodeAsync(couponCode, cancellationToken);

        if (coupon is null)
        {
            warnings.Add("Coupon code was not found.");
            return null;
        }

        if (!coupon.IsActive || coupon.ExpiryDate < DateTime.UtcNow)
        {
            warnings.Add("Coupon is expired or inactive.");
            return null;
        }

        if (subTotal < coupon.MinimumOrderAmount)
        {
            warnings.Add("Coupon minimum was not reached.");
            return null;
        }

        return coupon;
    }

    private static decimal CouponDiscount(Coupon coupon, decimal subTotal)
    {
        return string.Equals(coupon.DiscountType, OrderRules.PercentCoupon, StringComparison.OrdinalIgnoreCase)
            ? subTotal * coupon.DiscountValue / 100
            : coupon.DiscountValue;
    }

    private static decimal CalculateShipping(decimal subTotal, bool hasBackOrder, string? shippingMethod)
    {
        decimal shipping;

        if (subTotal < OrderRules.FreeShippingThreshold)
        {
            shipping = OrderRules.StandardShippingFee;
        }
        else if (hasBackOrder)
        {
            shipping = OrderRules.BackOrderShippingFee;
        }
        else
        {
            shipping = 0;
        }

        if (string.Equals(shippingMethod, OrderRules.ExpressShipping, StringComparison.OrdinalIgnoreCase))
        {
            shipping += OrderRules.ExpressSurcharge;
        }

        return shipping;
    }

    private static void ApplyPayment(Order order)
    {
        if (string.Equals(order.PaymentMethod, OrderRules.CardPayment, StringComparison.OrdinalIgnoreCase))
        {
            // Legacy wrapped this line in try { } catch { } - but nothing here can throw,
            // so the try/catch was removed instead of being "fixed".
            order.PaymentReference = $"PAY-{DateTime.UtcNow.Ticks}";
        }
        else if (string.Equals(order.PaymentMethod, OrderRules.InvoicePayment, StringComparison.OrdinalIgnoreCase))
        {
            order.Status = OrderStatus.AwaitingPayment;
        }
    }

    private static string DescribePayment(Order order)
    {
        if (order.PaymentReference is not null)
        {
            return "Card payment authorized";
        }

        return order.Status == OrderStatus.AwaitingPayment
            ? "Invoice payment is pending"
            : "Payment has not been processed";
    }

    private static void ThrowIfAny(List<string> errors)
    {
        if (errors.Count > 0)
        {
            throw new OrderValidationException(errors.ToList());
        }
    }

    private static OrderResponse ToResponse(Order order, IReadOnlyList<string> warnings)
    {
        return new OrderResponse(
            OrderId: order.Id,
            CustomerId: order.CustomerId,
            CustomerName: order.CustomerName,
            Status: order.Status,
            PaymentMessage: DescribePayment(order),
            Items: order.OrderItems
                .Select(i => new OrderLineResponse(i.ProductId, i.ProductName, i.Quantity, i.UnitPrice, i.LineTotal))
                .ToList(),
            ItemCount: order.ItemCount,
            SubTotal: order.SubTotal,
            Tax: order.TaxAmount,
            Shipping: order.ShippingAmount,
            Discount: order.DiscountAmount,
            Total: order.TotalAmount,
            CreatedAt: order.CreatedAt,
            Warnings: warnings);
    }
}
