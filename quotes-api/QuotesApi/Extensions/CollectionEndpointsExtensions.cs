using Microsoft.Extensions.Caching.Hybrid;
using QuotesApi.Auth;
using QuotesApi.Caching;
using QuotesApi.Contracts;
using QuotesApi.Models;
using QuotesApi.Repositories;
using QuotesApi.Time;

namespace QuotesApi.Extensions;

public static class CollectionEndpointsExtensions
{
    public static IEndpointRouteBuilder MapCollectionEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/collections");

        // Reading is open to everyone (same as GET /api/quotes).
        group.MapGet("/{id:int}", GetCollectionByIdAsync);

        // Day 5 piece 1: the full quotes (author + text) of one collection, in the order they were added.
        group.MapGet("/{id:int}/quotes", GetCollectionQuotesAsync);

        // Every endpoint that CHANGES data asks for a policy by name:
        // - no token / bad token        -> 401
        // - valid token, no quotes.write -> 403
        group.MapPost("/", CreateCollectionAsync)
            .RequireAuthorization(Policies.CanEditCollections);
        group.MapPost("/{id:int}/quotes/{quoteId:int}", AddQuoteToCollectionAsync)
            .RequireAuthorization(Policies.CanEditCollections);
        group.MapDelete("/{id:int}/quotes/{quoteId:int}", RemoveQuoteFromCollectionAsync)
            .RequireAuthorization(Policies.CanEditCollections);

        return app;
    }

    // If the name breaks the 3-80 rule, the Collection constructor throws a DomainException
    // and ExceptionHandlingMiddleware turns it into 400 ProblemDetails. No try/catch needed here.
    private static async Task<IResult> CreateCollectionAsync(
        CreateCollectionRequest request,
        ICollectionRepository repo,
        ILogger<Program> logger,
        CancellationToken ct)
    {
        var collection = new Collection(request.Name, request.OwnerId);
        await repo.Add(collection, ct);

        logger.LogInformation(
            "Created collection {CollectionId} for owner {OwnerId}", collection.Id, collection.OwnerId);

        return Results.Created(
            $"/api/collections/{collection.Id}", CollectionResponse.From(collection));
    }

    private static async Task<IResult> GetCollectionByIdAsync(
        int id, ICollectionRepository repo, CancellationToken ct)
    {
        var collection = await repo.GetById(id, ct);

        return collection is null
            ? CollectionNotFound(id)
            : Results.Ok(CollectionResponse.From(collection));
    }

    // Day 5 piece 1: this used to be an N+1 query (one SELECT per item in a loop).
    // The trace in Jaeger showed 31 SQL calls for a collection of 30 quotes.
    // Now it is always 2 queries, however many quotes the collection has:
    // 1 for the collection and its items, 1 for all the quotes (WHERE Id IN (...)).
    private static async Task<IResult> GetCollectionQuotesAsync(
        int id,
        ICollectionRepository collections,
        IQuoteRepository quotes,
        CancellationToken ct)
    {
        var collection = await collections.GetById(id, ct);
        if (collection is null)
            return CollectionNotFound(id);

        var orderedIds = collection.Items
            .OrderBy(i => i.AddedAt)
            .Select(i => i.QuoteId)
            .ToList();

        // One query for all quotes. The database does not keep our order,
        // so we put them in a dictionary and read them back in the order they were added.
        var quotesById = (await quotes.GetByIdsAsync(orderedIds, ct))
            .ToDictionary(q => q.Id);

        // A soft-deleted quote is not returned by the repository, so it is skipped.
        var result = orderedIds
            .Where(quotesById.ContainsKey)
            .Select(quoteId => QuoteResponse.From(quotesById[quoteId]))
            .ToList();

        return Results.Ok(result);
    }

    // The endpoint never touches the items table. It asks the aggregate root
    // (collection.AddItem) and the aggregate decides: duplicate? over 50? -> throws.
    private static async Task<IResult> AddQuoteToCollectionAsync(
        int id,
        int quoteId,
        ICollectionRepository collections,
        IQuoteRepository quotes,
        IClock clock,
        HybridCache cache,
        ILogger<Program> logger,
        CancellationToken ct)
    {
        var collection = await collections.GetById(id, ct);
        if (collection is null)
            return CollectionNotFound(id);

        // "Does this quote exist?" is a question about ANOTHER aggregate (Quote),
        // so the Collection cannot answer it. The endpoint checks before calling in.
        if (await quotes.GetByIdAsync(quoteId, ct) is null)
            return Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Quote not found",
                detail: $"No quote exists with id {quoteId}.");

        // The clock comes from DI (singleton) and is handed to the aggregate,
        // so the aggregate never reads the real system time by itself.
        collection.AddItem(quoteId, clock); // throws DomainException if an invariant would break
        await collections.Update(collection, ct);

        // The quote list shows SavedInCollections, so the cached pages are old now.
        await cache.ClearQuoteListAsync(logger);

        return Results.Ok(CollectionResponse.From(collection));
    }

    private static async Task<IResult> RemoveQuoteFromCollectionAsync(
        int id,
        int quoteId,
        ICollectionRepository repo,
        HybridCache cache,
        ILogger<Program> logger,
        CancellationToken ct)
    {
        var collection = await repo.GetById(id, ct);
        if (collection is null)
            return CollectionNotFound(id);

        // RemoveItem throws a DomainException (400) if the quote is not there.
        // For the API, "not there" is better reported as 404, so we check first.
        if (!collection.Contains(quoteId))
            return Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Quote not in collection",
                detail: $"Quote {quoteId} is not in collection {id}.");

        collection.RemoveItem(quoteId);
        await repo.Update(collection, ct);

        // The quote list shows SavedInCollections, so the cached pages are old now.
        await cache.ClearQuoteListAsync(logger);

        return Results.NoContent();
    }

    private static IResult CollectionNotFound(int id) =>
        Results.Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "Collection not found",
            detail: $"No collection exists with id {id}.");
}
