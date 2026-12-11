namespace QuotesApi.Models;

/// <summary>Which rule was broken, and on which field (so the API can say "author" or "text").</summary>
public sealed record DomainError(string Field, string Message);

/// <summary>
/// Either a value (success) or a DomainError (failure), never both.
/// The implicit conversions let Quote.Create simply "return quote;" or "return error;".
/// </summary>
public sealed class Result<T>
{
    private Result(T? value, DomainError? error)
    {
        Value = value;
        Error = error;
    }

    public T? Value { get; }
    public DomainError? Error { get; }
    public bool IsSuccess => Error is null;

    public static implicit operator Result<T>(T value) => new(value, null);
    public static implicit operator Result<T>(DomainError error) => new(default, error);
}
