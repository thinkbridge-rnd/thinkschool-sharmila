namespace QuotesApi.Models;

/// <summary>
/// Thrown by an aggregate when a business rule (invariant) would be broken.
/// The API turns this into a 400 ProblemDetails response in one central place
/// (ExceptionHandlingMiddleware), so endpoints never need try/catch for it.
/// </summary>
public class DomainException : Exception
{
    public DomainException(string message) : base(message) { }
}
