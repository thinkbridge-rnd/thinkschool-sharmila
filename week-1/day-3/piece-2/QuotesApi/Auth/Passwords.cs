namespace QuotesApi.Auth;

/// <summary>
/// The only place that touches BCrypt. We never write our own hashing:
/// BCrypt adds a random salt to every hash and is slow on purpose, which makes
/// guessing passwords from a stolen hash very expensive.
/// </summary>
public static class Passwords
{
    // 2^12 rounds: roughly a quarter of a second per hash on a normal laptop.
    // Slow enough to hurt an attacker, fast enough for a login request.
    public const int WorkFactor = 12;

    // Hash of a random value, used when the email does not exist (see VerifyAgainstDummy).
    private static readonly Lazy<string> DummyHash =
        new(() => BCrypt.Net.BCrypt.HashPassword(Guid.NewGuid().ToString(), WorkFactor));

    public static string Hash(string password) =>
        BCrypt.Net.BCrypt.HashPassword(password, WorkFactor);

    public static bool Verify(string password, string passwordHash) =>
        BCrypt.Net.BCrypt.Verify(password, passwordHash);

    /// <summary>
    /// Runs one BCrypt check that always fails. When the email is unknown we still spend
    /// the same time as a real check, so an attacker cannot tell from the response time
    /// which emails have an account.
    /// </summary>
    public static void VerifyAgainstDummy(string password) =>
        BCrypt.Net.BCrypt.Verify(password, DummyHash.Value);
}
