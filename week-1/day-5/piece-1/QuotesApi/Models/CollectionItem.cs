namespace QuotesApi.Models;

/// <summary>
/// Value object: "this quote was added at this time".
/// It has no identity of its own and cannot be changed after it is created
/// (a positional record's properties are init-only). EF Core stores it as an
/// owned type, in a table that belongs to the Collection.
/// </summary>
public sealed record CollectionItem(int QuoteId, DateTime AddedAt);
