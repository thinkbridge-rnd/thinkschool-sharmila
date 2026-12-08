namespace OrderApi.Services.Validation;

/// <summary>The customer must exist, be active and not be on credit hold.</summary>
public class CustomerCanOrderRule : IOrderRule
{
    public IEnumerable<string> Check(OrderValidationContext context)
    {
        var customer = context.Customer;

        if (customer is null)
        {
            yield return "Customer was not found";
            yield break;
        }

        if (!customer.IsActive)
        {
            yield return "Customer account is inactive";
        }

        if (customer.CreditHold)
        {
            yield return "Customer is on credit hold";
        }
    }
}
