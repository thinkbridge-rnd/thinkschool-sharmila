using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.Models;

namespace QuotesApi.Repositories;

public class CollectionRepository : ICollectionRepository
{
    private readonly QuotesDbContext _db;

    public CollectionRepository(QuotesDbContext db)
    {
        _db = db;
    }

    public async Task<Collection?> GetById(int id, CancellationToken ct)
    {
        return await _db.Collections
            .Include(c => c.Items)
            .FirstOrDefaultAsync(c => c.Id == id, ct);
    }

    public async Task Add(Collection collection, CancellationToken ct)
    {
        _db.Collections.Add(collection);
        await _db.SaveChangesAsync(ct);
    }

    public async Task Update(Collection collection, CancellationToken ct)
    {
        // The collection was loaded by GetById on this same DbContext, so EF is
        // already tracking it and has noticed the added/removed items.
        // Saving is enough; calling _db.Update() would mark every row as changed.
        await _db.SaveChangesAsync(ct);
    }

    public async Task Delete(Collection collection, CancellationToken ct)
    {
        _db.Collections.Remove(collection);
        await _db.SaveChangesAsync(ct);
    }
}