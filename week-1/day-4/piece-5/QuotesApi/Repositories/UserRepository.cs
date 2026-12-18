using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.Models;

namespace QuotesApi.Repositories;

public sealed class UserRepository : IUserRepository
{
    private readonly QuotesDbContext _db;

    public UserRepository(QuotesDbContext db) => _db = db;

    public Task<User?> GetByEmailAsync(string email, CancellationToken ct)
    {
        var normalized = User.NormalizeEmail(email);

        return _db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Email == normalized, ct);
    }
}
