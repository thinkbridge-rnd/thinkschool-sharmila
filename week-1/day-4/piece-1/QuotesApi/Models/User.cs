namespace QuotesApi.Models;

/// <summary>
/// A person who can log in. Only the BCrypt hash of the password is stored,
/// never the password itself, so a stolen database does not reveal passwords.
/// </summary>
public class User
{
    public const int MaxEmailLength = 254;

    // Used only by EF Core when it loads a user from the database.
    private User() { }

    private User(string email, string passwordHash)
    {
        Email = email;
        PasswordHash = passwordHash;
    }

    public int Id { get; private set; }
    public string Email { get; private set; } = string.Empty;
    public string PasswordHash { get; private set; } = string.Empty;

    /// <summary>
    /// The email is stored trimmed and lower-case, so "Me@Mail.com" and "me@mail.com"
    /// are the same account and the unique index in the database can catch duplicates.
    /// </summary>
    public static User Create(string email, string passwordHash) =>
        new(NormalizeEmail(email), passwordHash);

    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();
}
