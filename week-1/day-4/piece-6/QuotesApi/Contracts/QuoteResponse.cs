using QuotesApi.Models;

namespace QuotesApi.Contracts;

// What the API sends back for a quote. Kept separate from the domain class so the
// internal IsDeleted flag never leaks into the JSON (deleted quotes are never returned anyway).
public sealed record QuoteResponse(int Id, string Author, string Text)
{
    public static QuoteResponse From(Quote quote) => new(quote.Id, quote.Author, quote.Text);
}
