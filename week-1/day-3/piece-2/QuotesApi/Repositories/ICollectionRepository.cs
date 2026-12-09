using QuotesApi.Models;

namespace QuotesApi.Repositories;

public interface ICollectionRepository
{
    Task<Collection?> GetById(int id, CancellationToken ct);
    Task Add(Collection collection, CancellationToken ct);
    Task Update(Collection collection, CancellationToken ct);
    Task Delete(Collection collection, CancellationToken ct);
}