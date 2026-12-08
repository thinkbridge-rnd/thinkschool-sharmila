namespace OrderApi.Exceptions;

/// <summary>
/// Thrown by the service when the order breaks a business rule
/// (unknown customer, not enough stock, ...). It carries every error found,
/// so the client gets the full list in one 400 response.
/// The controller catches exactly this type - nothing broader.
/// </summary>
public class OrderValidationException : Exception
{
    public IReadOnlyList<string> Errors { get; }

    public OrderValidationException(IReadOnlyList<string> errors)
        : base("Order validation failed: " + string.Join("; ", errors))
    {
        Errors = errors;
    }
}
