using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using QuotesApi.Caching;
using QuotesApi.Contracts;
using QuotesApi.Data;

namespace QuotesApi.Features.Quotes.Queries;

/// <summary>
/// READ side: "give me one page of the quote list". It never changes anything.
/// Page and Size are already checked by PagingValidator in the endpoint.
/// </summary>
public sealed record GetQuotesQuery(int Page, int Size) : IRequest<PagedResult<QuoteListItem>>;

/// <summary>
/// Reads straight from the DbContext, not through IQuoteRepository and not through the Quote
/// domain model: a read has no rules to protect, it only needs the right shape.
/// The result is cached with HybridCache, because this is the most used read.
/// </summary>
public sealed class GetQuotesHandler : IRequestHandler<GetQuotesQuery, PagedResult<QuoteListItem>>
{
    private readonly HybridCache _cache;
    private readonly IServiceScopeFactory _scopes;
    private readonly QuoteCacheStats _stats;
    private readonly bool _cacheEnabled;

    public GetQuotesHandler(
        HybridCache cache,
        IServiceScopeFactory scopes,
        QuoteCacheStats stats,
        IConfiguration configuration)
    {
        _cache = cache;
        _scopes = scopes;
        _stats = stats;

        // On by default. It is switched off only to measure the list without the cache.
        _cacheEnabled = configuration.GetValue("QuoteCache:Enabled", true);
    }

    public async Task<PagedResult<QuoteListItem>> Handle(GetQuotesQuery query, CancellationToken ct)
    {
        _stats.CountRequest();

        if (!_cacheEnabled)
            return await LoadFromDbAsync(query, ct);

        // Stampede protection: when many requests ask for the same page and it is not cached,
        // GetOrCreateAsync runs LoadFromDbAsync once and gives all of them the same result.
        return await _cache.GetOrCreateAsync(
            QuoteCache.ListKey(query.Page, query.Size),
            async token => await LoadFromDbAsync(query, token),
            tags: [QuoteCache.ListTag],
            cancellationToken: ct);
    }

    private async Task<PagedResult<QuoteListItem>> LoadFromDbAsync(GetQuotesQuery query, CancellationToken ct)
    {
        _stats.CountDbLoad();

        // Its own DbContext, not the one of the request: other requests may still be waiting for
        // this load after the request that started it was cancelled and its DbContext disposed.
        await using var scope = _scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();

        // The query filter in QuotesDbContext adds "WHERE IsDeleted = 0" to both queries.
        var totalCount = await db.Quotes.CountAsync(ct);

        // A projection (Select into a DTO), so:
        // - SQL reads only the columns the list needs, not whole Quote rows;
        // - no AsNoTracking is needed: EF only tracks entities, and QuoteListItem is not one;
        // - the collection count is a subquery inside the SAME SQL statement, so it is
        //   still one query per page, not one extra query per quote (no N+1).
        var items = await db.Quotes
            .OrderBy(q => q.Id)
            .Skip((query.Page - 1) * query.Size)
            .Take(query.Size)
            .Select(q => new QuoteListItem(
                q.Id,
                q.Author,
                q.Text,
                q.CreatedAt,
                db.Collections.Count(c => c.Items.Any(i => i.QuoteId == q.Id))))
            .ToListAsync(ct);

        return new PagedResult<QuoteListItem>(items, query.Page, query.Size, totalCount);
    }
}
