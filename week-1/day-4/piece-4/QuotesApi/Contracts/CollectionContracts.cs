using QuotesApi.Models;

namespace QuotesApi.Contracts;

// What the client sends to create a collection (JSON body).
public sealed record CreateCollectionRequest(string? Name, string? OwnerId);

// What the API sends back. Kept separate from the domain class so the
// JSON shape can stay stable even if the Collection class changes inside.
public sealed record CollectionItemResponse(int QuoteId, DateTime AddedAt);

public sealed record CollectionResponse(
    int Id,
    string Name,
    string OwnerId,
    IReadOnlyList<CollectionItemResponse> Items)
{
    public static CollectionResponse From(Collection collection) => new(
        collection.Id,
        collection.Name,
        collection.OwnerId,
        collection.Items
            .Select(i => new CollectionItemResponse(i.QuoteId, i.AddedAt))
            .ToList());
}
