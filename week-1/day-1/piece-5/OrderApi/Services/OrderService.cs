using OrderApi.Exceptions;
using OrderApi.Models;
using OrderApi.Repositories;
using OrderApi.Services.Validation;

namespace OrderApi.Services;

/// <summary>
/// All the business rules that used to live inside the legacy controller action.
/// It knows nothing about HTTP (no status codes) and nothing about EF Core
/// (it only talks to IOrderRepository), so it can be unit-tested with a fake repository.
///
/// Pricing rules are kept the SAME as the legacy code on purpose - a refactor changes
/// structure, not behaviour. Only the bugs were fixed (see piece-4/REFACTOR_NOTES.md).
///
/// Piece 5: the validation checks moved out into IOrderRule classes (Strategy pattern).
/// The service gets them all from DI and just runs them, so adding a rule never touches this file.
/// </summary>
public class OrderService : IOrderService
{
    private readonly IOrderRepository _repository;
    private readonly IEnumerable<IOrderRule> _rules;
    private readonly ILogger<OrderService> _logger;

    public OrderService(
        IOrderRepository repository,
        IEnumerable<IOrderRule> rules,
        ILogger<OrderService> logger)
    {
        _repository = repository;
        _rules = rules;
        _logger = logger;
    }

    public async Task<OrderResponse> CreateOrderAsync(
        CreateOrderRequest request, CancellationToken cancellationToken)
    {
        // Legacy bug fix: the old code read request.CustomerId BEFORE checking request for null.
        ArgumentNullException.ThrowIfNull(request);

        var warnings = new List<string>();

        // ---- 1. Load what the rules need: ONE customer query + ONE product query ------
        var customer = await _repository.GetCustomerAsync(request.CustomerId, cancellationToken);

        // request.Items can be null or contain null lines here (the unit tests skip model
        // binding), so filter before reading ProductId.
        var lines = (request.Items ?? []).Where(l => l is not null).ToList();
        var productIds = lines.Select(l => l.ProductId).Distinct().ToList();
        var products = productIds.Count == 0
            ? new Dictionary<int, Product>()
            : (await _repository.GetProductsAsync(productIds, cancellationToken)).ToDictionary(p => p.Id);

        // ---- 2. Run every validation rule, collect ALL errors, throw once -------------
        var context = new OrderValidationContext(request, customer, products);
        var errors = _rules.SelectMany(rule => rule.Check(context)).ToList();
        ThrowIfAny(errors);

        // If the rules passed, CustomerCanOrderRule guarantees a customer. Fail loudly
        // (500, not a silent null) if someone ever removes that rule from the list.
        var validCustomer = customer
            ?? throw new InvalidOperationException($"{nameof(CustomerCanOrderRule)} must be registered.");

        // ---- 3. Build order lines (all lines are valid now) ---------------------------
        var orderItems = new List<OrderItem>();
        decimal subTotal = 0, tax = 0, discount = 0;
        var hasBackOrder = false;

        foreach (var line in lines)
        {
            // ProductAvailableRule guarantees the product exists. Same loud failure as the
            // customer check above if that rule is ever removed (instead of a KeyNotFoundException).
            if (!products.TryGetValue(line.ProductId, out var product))
            {
                throw new InvalidOperationException($"{nameof(ProductAvailableRule)} must be registered.");
            }

            // StockAvailableRule already rejected shortages for products that do NOT allow
            // back-orders, so a shortage here means "back-ordered": warn and continue.
            // This compares with the stock left after earlier lines of the same product.
            if (product.StockQuantity < line.Quantity)
            {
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
