using Microsoft.EntityFrameworkCore;
using QuotesApi.Auth;
using QuotesApi.Models;

namespace QuotesApi.Data;

/// <summary>
/// There is no sign-up endpoint in this piece, so without a seeded user nobody could log in.
/// In Development only, this creates one user from the "SeedUser" section (SeedUserOptions,
/// kept in user-secrets, never in appsettings.json). If Email or Password is not set, it does nothing.
/// </summary>
public static class DevUserSeeder
{
    public static async Task SeedAsync(
        QuotesDbContext db, SeedUserOptions seedUser, IHostEnvironment environment, CancellationToken ct)
    {
        if (!environment.IsDevelopment())
            return;

        var email = seedUser.Email;
        var password = seedUser.Password;

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(password))
            return;

        var normalized = User.NormalizeEmail(email);
        if (await db.Users.AnyAsync(u => u.Email == normalized, ct))
            return;

        db.Users.Add(User.Create(email, Passwords.Hash(password)));
        await db.SaveChangesAsync(ct);
    }
}
