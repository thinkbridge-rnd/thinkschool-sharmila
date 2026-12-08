using OrderApi.Models;

namespace OrderApi.Services.Validation;

/// <summary>
/// One business rule an order must pass (Strategy pattern).
/// The service runs every registered rule and collects all the errors.
/// To add a new rule: write a new class that implements this interface and
/// add one line to <see cref="OrderRuleRegistration"/>. OrderService does not change.
///
/// Note: CustomerCanOrderRule and ProductAvailableRule are REQUIRED. OrderService relies on them
/// (customer exists, product exists) and throws InvalidOperationException if they are missing.
/// The other rules can be added or removed freely.
/// </summary>
public interface IOrderRule
{
    /// <summary>Returns one message per problem found, or nothing if the order is fine.</summary>
    IEnumerable<string> Check(OrderValidationContext context);
}

/// <summary>
/// Everything a rule may look at. The service loads it once (one customer query,
/// one product query) so rules never touch the database themselves.
/// </summary>
/// <param name="Request">The order as the client sent it.</param>
/// <param name="Customer">Null when the customer id was not found.</param>
/// <param name="Products">Products from the database, by id. A missing id means "not found".</param>
public record OrderValidationContext(
    CreateOrderRequest Request,
    Customer? Customer,
    IReadOnlyDictionary<int, Product> Products)
{
    /// <summary>The request lines, skipping null entries (ItemListRule reports those).</summary>
    public IEnumerable<CreateOrderLineRequest> Lines =>
        (Request.Items ?? []).Where(line => line is not null);

    /// <summary>
    /// Lines that pass QuantityRangeRule and ProductAvailableRule, with their product.
    /// Rules that build on those two (like StockAvailableRule) use this so they don't
    /// report a second error for a line that is already rejected. If either rule's
    /// conditions change, change them here too.
    /// </summary>
    public IEnumerable<(CreateOrderLineRequest Line, Product Product)> ValidLines =>
        Lines
            .Where(line => line.Quantity >= OrderRules.MinQuantityPerLine
                        && line.Quantity <= OrderRules.MaxQuantityPerLine)
            .Select(line => (Line: line, Product: Products.GetValueOrDefault(line.ProductId)))
            .Where(pair => pair.Product is { IsDeleted: false, IsActive: true, Price: > 0 })
            .Select(pair => (pair.Line, pair.Product!));
}
