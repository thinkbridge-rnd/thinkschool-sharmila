using QuotesApi.Models;

namespace QuotesApi.Repositories;

public interface IUserRepository
{
    Task<User?> GetByEmailAsync(string email, CancellationToken ct);
}
