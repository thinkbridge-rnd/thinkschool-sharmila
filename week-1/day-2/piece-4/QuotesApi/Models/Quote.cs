namespace QuotesApi.Models;

/// <summary>
/// Rich domain model for a quote. The rules live HERE, not in the endpoint:
/// - Author is 1-200 characters, Text is 1-1000 characters (after trimming spaces).
/// - Once created, Text (and Author) can never change: the setters are private and
///   there is no method that changes them.
/// - The only change allowed after creation is a soft delete (IsDeleted = true).
/// The only way to make a new Quote is Quote.Create(...), so an invalid Quote cannot exist.
/// </summary>
public class Quote
{
    public const int MaxAuthorLength = 200;
    public const int MaxTextLength = 1000;

    // Used only by EF Core when it loads a quote from the database.
    private Quote() { }

    private Quote(string author, string text)
    {
        Author = author;
        Text = text;
    }

    public int Id { get; private set; }
    public string Author { get; private set; } = string.Empty;
    public string Text { get; private set; } = string.Empty;
    public bool IsDeleted { get; private set; }

    /// <summary>
    /// Returns either a valid Quote or a DomainError that says which rule was broken.
    /// It does not throw for bad input: bad input from a client is expected, not exceptional.
    /// </summary>
    public static Result<Quote> Create(string? author, string? text)
    {
        var trimmedAuthor = author?.Trim() ?? string.Empty;
        var trimmedText = text?.Trim() ?? string.Empty;

        if (trimmedAuthor.Length is < 1 or > MaxAuthorLength)
            return new DomainError("author", $"Author must be between 1 and {MaxAuthorLength} characters.");

        if (trimmedText.Length is < 1 or > MaxTextLength)
            return new DomainError("text", $"Quote text must be between 1 and {MaxTextLength} characters.");

        return new Quote(trimmedAuthor, trimmedText);
    }

    /// <summary>
    /// Soft delete: the row stays in the database (so collections that point at it
    /// do not end up with a dangling id), but the API no longer shows it.
    /// Deleting twice is harmless.
    /// </summary>
    public void Delete() => IsDeleted = true;
}
