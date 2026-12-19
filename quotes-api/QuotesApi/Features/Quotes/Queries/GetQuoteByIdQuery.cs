using MediatR;
using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;

namespace QuotesApi.Features.Quotes.Queries;

/// <summary>
/// READ side: "give me one quote for its details page". Answers null when there is no such
/// (not-deleted) quote, so the endpoint can say 404.
/// </summary>
public sealed record GetQuoteByIdQuery(int Id) : IRequest<QuoteDetails?>;

public sealed class GetQuoteByIdHandler : IRequestHandler<GetQuoteByIdQuery, QuoteDetails?>
{
    private readonly QuotesDbContext _db;

    public GetQuoteByIdHandler(QuotesDbContext db)
    {
        _db = db;
    }

    public async Task<QuoteDetails?> Handle(GetQuoteByIdQuery query, CancellationToken ct)
    {
        // One projection: the quote's own columns plus the names of the collections that hold it.
        // The query filter in QuotesDbContext hides soft-deleted quotes, so a deleted quote -> null.
        return await _db.Quotes
            .Where(q => q.Id == query.Id)
            .Select(q => new QuoteDetails(
                q.Id,
                q.Author,
                q.Text,
                q.CreatedAt,
                _db.Collections
                    .Where(c => c.Items.Any(i => i.QuoteId == q.Id))
                    .OrderBy(c => c.Name)
                    .Select(c => c.Name)
                    .ToList()))
            .FirstOrDefaultAsync(ct);
    }
}
