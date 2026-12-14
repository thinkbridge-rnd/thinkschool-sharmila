using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.Models;

namespace QuotesApi.Repositories;

public class QuoteRepository : IQuoteRepository
{
    private readonly QuotesDbContext _db;
    private readonly ILogger<QuoteRepository> _logger;

    public QuoteRepository(QuotesDbContext db, ILogger<QuoteRepository> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task<(IReadOnlyList<Quote> Items, int TotalCount)> GetPageAsync(
        int page, int size, CancellationToken ct)
    {
        var totalCount = await _db.Quotes.CountAsync(ct);

        var items = await _db.Quotes
            .AsNoTracking()
            .OrderBy(q => q.Id)
            .Skip((page - 1) * size)
            .Take(size)
            .ToListAsync(ct);

        return (items, totalCount);
    }

    public async Task<Quote?> GetByIdAsync(int id, CancellationToken ct)
    {
        return await _db.Quotes
            .AsNoTracking()
            .FirstOrDefaultAsync(q => q.Id == id, ct);
    }

    public async Task<IReadOnlyList<Quote>> GetByIdsAsync(
        IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        if (ids.Count == 0)
            return [];

        // EF Core turns ids.Contains(q.Id) into a single SQL query: WHERE [Id] IN (...).
        return await _db.Quotes
            .AsNoTracking()
            .Where(q => ids.Contains(q.Id))
            .ToListAsync(ct);
    }

    public async Task<Quote> AddAsync(Quote quote, CancellationToken ct)
    {
        _db.Quotes.Add(quote);
        await _db.SaveChangesAsync(ct);

        _logger.LogInformation(
            "Created quote {QuoteId} by {Author}", quote.Id, quote.Author);

        return quote;
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken ct)
    {
        // Load the quote tracked (no AsNoTracking) so EF notices the change.
        // The query filter in QuotesDbContext skips quotes that are already deleted.
        var quote = await _db.Quotes.FirstOrDefaultAsync(q => q.Id == id, ct);

        if (quote is null)
        {
            _logger.LogInformation("Delete skipped: quote {QuoteId} not found", id);
            return false;
        }

        // The domain decides what "delete" means (set the flag). The repository only saves.
        quote.Delete();
        await _db.SaveChangesAsync(ct);

        _logger.LogInformation("Soft-deleted quote {QuoteId}", id);
        return true;
    }
}
