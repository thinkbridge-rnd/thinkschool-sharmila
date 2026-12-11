using QuotesApi.Models;

namespace QuotesApi.Repositories;

public interface IQuoteRepository
{
    Task<(IReadOnlyList<Quote> Items, int TotalCount)> GetPageAsync(
        int page, int size, CancellationToken ct);

    Task<Quote?> GetByIdAsync(int id, CancellationToken ct);

    // Many quotes in ONE database query (WHERE Id IN (...)). Ids that do not exist,
    // or belong to soft-deleted quotes, are simply not in the result.
    Task<IReadOnlyList<Quote>> GetByIdsAsync(IReadOnlyCollection<int> ids, CancellationToken ct);

    Task<Quote> AddAsync(Quote quote, CancellationToken ct);

    // Soft delete. Returns false when there is no (not-yet-deleted) quote with this id.
    Task<bool> DeleteAsync(int id, CancellationToken ct);
}
