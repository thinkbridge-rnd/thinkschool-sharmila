namespace QuotesApi.Validation;

/// <summary>
/// Checks the ?page= and ?size= values of GET /api/quotes.
/// It lives in its own class (not inside the endpoint) so a unit test can call it directly.
/// The result has the same shape Results.ValidationProblem expects: field name -> messages.
/// An empty dictionary means "no errors".
/// </summary>
public static class PagingValidator
{
    public const int DefaultPage = 1;
    public const int DefaultPageSize = 10;
    public const int MaxPageSize = 100;

    public static Dictionary<string, string[]> Validate(int page, int size)
    {
        var errors = new Dictionary<string, string[]>();

        if (page < 1)
            errors["page"] = ["Page must be 1 or greater."];

        if (size < 1 || size > MaxPageSize)
            errors["size"] = [$"Size must be between 1 and {MaxPageSize}."];

        return errors;
    }
}
