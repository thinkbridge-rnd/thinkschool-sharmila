using Microsoft.EntityFrameworkCore;
using QuotesApi.Auth;
using QuotesApi.Models;

namespace QuotesApi.Data;

/// <summary>
/// There is no sign-up endpoint, so without a seeded user nobody could log in.
/// This creates one user from the "SeedUser" section (SeedUserOptions, never in appsettings.json):
/// - in Development, whenever Email and Password are set (user-secrets);
/// - anywhere else (the deployed API runs as Production) ONLY when SeedUser:Enabled is also true.
///   Day 5 piece 7 turns it on in Azure so the smoke test can log in.
/// If Email or Password is not set, it does nothing.
/// </summary>
public static class DevUserSeeder
{
    public static async Task SeedAsync(
        QuotesDbContext db, SeedUserOptions seedUser, IHostEnvironment environment, CancellationToken ct)
    {
        // A user with a known password is a security risk, so outside Development
        // it must be switched on explicitly.
        if (!environment.IsDevelopment() && !seedUser.Enabled)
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
