using QuotesApi.Contracts;

namespace QuotesApi.Validation;

/// <summary>
/// The create-quote rules, moved out of the endpoint into their own small service.
/// Registered as Transient: it is cheap to create and keeps no state between calls,
/// so a fresh instance each time it is resolved costs nothing and can never leak data
/// from one request into another.
/// </summary>
public sealed class CreateQuoteValidator : ICreateQuoteValidator
{
    public const int MaxAuthorLength = 100;
    public const int MaxTextLength = 1000;

    public Dictionary<string, string[]> Validate(CreateQuoteRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(request.Author))
            errors["author"] = ["Author is required."];
        else if (request.Author.Trim().Length > MaxAuthorLength)
            errors["author"] = [$"Author must be {MaxAuthorLength} characters or fewer."];

        if (string.IsNullOrWhiteSpace(request.Text))
            errors["text"] = ["Quote text is required."];
        else if (request.Text.Trim().Length > MaxTextLength)
            errors["text"] = [$"Quote text must be {MaxTextLength} characters or fewer."];

        return errors;
    }
}
