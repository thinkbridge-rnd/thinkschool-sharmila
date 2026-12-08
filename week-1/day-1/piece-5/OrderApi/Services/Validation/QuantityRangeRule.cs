namespace OrderApi.Services.Validation;

/// <summary>Every line's quantity must be inside the allowed range (this also rejects 0 and negatives).</summary>
public class QuantityRangeRule : IOrderRule
{
    public IEnumerable<string> Check(OrderValidationContext context)
    {
        foreach (var line in context.Lines)
        {
            if (line.Quantity < OrderRules.MinQuantityPerLine || line.Quantity > OrderRules.MaxQuantityPerLine)
            {
                yield return $"Quantity must be between {OrderRules.MinQuantityPerLine} and {OrderRules.MaxQuantityPerLine}";
            }
        }
    }
}
