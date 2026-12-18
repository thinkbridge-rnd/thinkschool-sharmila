namespace QuotesApi.Contracts;

/// <summary>
/// One row of the author summary: how many quotes an author has, and their latest quote.
/// </summary>
public record AuthorSummaryResponse(
    string Author,
    int QuoteCount,
    string? LatestQuote,
    DateTime? LatestQuoteAt);
