using QuotesApi.Contracts;

namespace QuotesApi.Validation;

public interface ICreateQuoteValidator
{
    /// <summary>
    /// Checks a create-quote request. Returns an empty dictionary when the request is valid,
    /// otherwise field name -> error messages (the shape Results.ValidationProblem expects).
    /// </summary>
    Dictionary<string, string[]> Validate(CreateQuoteRequest request);
}
