namespace OrderApi.Services.Validation;

/// <summary>Every product must exist, be active, not be deleted and have a real price.</summary>
public class ProductAvailableRule : IOrderRule
{
    public IEnumerable<string> Check(OrderValidationContext context)
    {
        foreach (var line in context.Lines)
        {
            if (!context.Products.TryGetValue(line.ProductId, out var product))
            {
                yield return $"Product {line.ProductId} was not found";
                continue;
            }

            if (product.IsDeleted || !product.IsActive)
            {
                yield return $"{product.Name} is not available";
                continue;
            }

            if (product.Price <= 0)
            {
                yield return $"{product.Name} has an invalid price";
            }
        }
    }
}
