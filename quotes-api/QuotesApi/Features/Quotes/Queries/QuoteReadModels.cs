namespace QuotesApi.Features.Quotes.Queries;

// READ MODELS: shaped for the screen that shows them, not for the database.
// They are denormalized: they carry values that live in OTHER tables (collections),
// already counted or joined by the database, so the client needs no extra calls.
// They have no rules and no behaviour: they are only ever read, never saved.

/// <summary>
/// One row of the quote list (GET /api/quotes).
/// SavedInCollections = how many collections contain this quote (from the collection items table).
/// </summary>
public sealed record QuoteListItem(
    int Id,
    string Author,
    string Text,
    DateTime CreatedAt,
    int SavedInCollections);

/// <summary>
/// One quote on its own page (GET /api/quotes/{id}).
/// Collections = the names of the collections that contain this quote, A to Z.
/// </summary>
public sealed record QuoteDetails(
    int Id,
    string Author,
    string Text,
    DateTime CreatedAt,
    IReadOnlyList<string> Collections);
