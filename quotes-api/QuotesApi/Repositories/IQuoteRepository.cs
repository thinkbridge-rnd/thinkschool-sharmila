using QuotesApi.Models;

namespace QuotesApi.Repositories;

// The WRITE side of quotes (and the "does this quote exist / who owns it?" checks).
// The quote list and the quote details screens do not use this repository any more:
// they read through the query handlers in Features/Quotes/Queries (CQRS-lite).
public interface IQuoteRepository
{
    Task<Quote?> GetByIdAsync(int id, CancellationToken ct);

    // Many quotes in ONE database query (WHERE Id IN (...)). Ids that do not exist,
    // or belong to soft-deleted quotes, are simply not in the result.
    Task<IReadOnlyList<Quote>> GetByIdsAsync(IReadOnlyCollection<int> ids, CancellationToken ct);

    Task<Quote> AddAsync(Quote quote, CancellationToken ct);

    // Soft delete. Returns false when there is no (not-yet-deleted) quote with this id.
    Task<bool> DeleteAsync(int id, CancellationToken ct);
}
