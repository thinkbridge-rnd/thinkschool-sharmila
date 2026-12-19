using MediatR;
using Microsoft.EntityFrameworkCore;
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
/// </summary>
public sealed class GetQuotesHandler : IRequestHandler<GetQuotesQuery, PagedResult<QuoteListItem>>
{
    private readonly QuotesDbContext _db;

    public GetQuotesHandler(QuotesDbContext db)
    {
        _db = db;
    }

    public async Task<PagedResult<QuoteListItem>> Handle(GetQuotesQuery query, CancellationToken ct)
    {
        // The query filter in QuotesDbContext adds "WHERE IsDeleted = 0" to both queries.
        var totalCount = await _db.Quotes.CountAsync(ct);

        // A projection (Select into a DTO), so:
        // - SQL reads only the columns the list needs, not whole Quote rows;
        // - no AsNoTracking is needed: EF only tracks entities, and QuoteListItem is not one;
        // - the collection count is a subquery inside the SAME SQL statement, so it is
        //   still one query per page, not one extra query per quote (no N+1).
        var items = await _db.Quotes
            .OrderBy(q => q.Id)
            .Skip((query.Page - 1) * query.Size)
            .Take(query.Size)
            .Select(q => new QuoteListItem(
                q.Id,
                q.Author,
                q.Text,
                q.CreatedAt,
                _db.Collections.Count(c => c.Items.Any(i => i.QuoteId == q.Id))))
            .ToListAsync(ct);

        return new PagedResult<QuoteListItem>(items, query.Page, query.Size, totalCount);
    }
}
