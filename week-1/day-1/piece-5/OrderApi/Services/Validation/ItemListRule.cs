namespace OrderApi.Services.Validation;

/// <summary>At least one line, not too many lines, and no empty (null) lines.</summary>
public class ItemListRule : IOrderRule
{
    public IEnumerable<string> Check(OrderValidationContext context)
    {
        var items = context.Request.Items;

        if (items is null || items.Count == 0)
        {
            yield return "Add at least one product";
            yield break;
        }

        if (items.Count > OrderRules.MaxDistinctItems)
        {
            yield return $"Orders cannot contain more than {OrderRules.MaxDistinctItems} different items";
        }

        foreach (var line in items)
        {
            if (line is null)
            {
                yield return "An order line is invalid";
            }
        }
    }
}
