namespace OrderApi.Services.Validation;

/// <summary>
/// There must be enough stock, unless the product allows back-orders.
/// Quantities are ADDED UP per product: two lines of 3 for a product with 5 in stock
/// must fail. (The old in-loop check caught this because it reduced stock line by line;
/// a simple per-line check here would have silently lost that.)
///
/// Only OrderValidationContext.ValidLines are counted (lines that passed QuantityRangeRule and
/// ProductAvailableRule), the same as Piece 4, where a line that failed those checks never
/// reached the stock check. This avoids a second "Not enough stock" error for a product that
/// is already "not available" or has an invalid price.
/// </summary>
public class StockAvailableRule : IOrderRule
{
    public IEnumerable<string> Check(OrderValidationContext context)
    {
        // ValidLines skips lines the other rules already reject (bad quantity, missing,
        // unavailable or badly priced product), so each problem gets one error.
        var totalQuantityPerProduct = context.ValidLines
            .GroupBy(valid => valid.Product)
            // Sum as long: adding up many int quantities could overflow int (OverflowException = 500).
            .Select(group => new { Product = group.Key, Quantity = group.Sum(valid => (long)valid.Line.Quantity) });

        foreach (var ordered in totalQuantityPerProduct)
        {
            if (ordered.Product.StockQuantity < ordered.Quantity && !ordered.Product.AllowBackOrder)
            {
                yield return $"Not enough stock for {ordered.Product.Name}";
            }
        }
    }
}
