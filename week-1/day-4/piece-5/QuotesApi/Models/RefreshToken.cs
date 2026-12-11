namespace QuotesApi.Models;

/// <summary>
/// One refresh token stored in the database. We store only the SHA-256 HASH of the token,
/// never the token itself, so a stolen database cannot be used to log in.
///
/// Tokens form a chain: when token A is used to refresh, A is revoked and A.ReplacedByToken
/// points at the new token B. All tokens that come from the same login are one "family".
/// </summary>
public class RefreshToken
{
    // SHA-256 = 32 bytes = 64 hex characters.
    public const int TokenHashLength = 64;

    // Used only by EF Core when it loads a row from the database.
    private RefreshToken() { }

    private RefreshToken(string tokenHash, int userId, DateTimeOffset expiresAt)
    {
        Token = tokenHash;
        UserId = userId;
        ExpiresAt = expiresAt;
    }

    public int Id { get; private set; }

    /// <summary>Hash of the token (not the token itself).</summary>
    public string Token { get; private set; } = string.Empty;

    public int UserId { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    /// <summary>Null = still usable. A time = cancelled at that moment.</summary>
    public DateTimeOffset? RevokedAt { get; private set; }

    /// <summary>Hash of the token that replaced this one during a refresh. This links the chain.</summary>
    public string? ReplacedByToken { get; private set; }

    public static RefreshToken Create(string tokenHash, int userId, DateTimeOffset expiresAt) =>
        new(tokenHash, userId, expiresAt);

    // These checks run in C#, not in SQL: the rules live in the model and are unit-tested without a database.
    public bool IsExpired(DateTimeOffset now) => now >= ExpiresAt;

    public bool IsRevoked => RevokedAt is not null;

    /// <summary>
    /// True when this token was already used for a refresh. Seeing such a token again means
    /// someone kept a copy of it: that is token reuse.
    /// </summary>
    public bool WasReplaced => ReplacedByToken is not null;

    /// <summary>
    /// Decides whether this token can be used for a refresh at the given time.
    /// The ORDER of the checks is the important part:
    /// - Reused comes first. A replaced token is always revoked (and may be expired) too,
    ///   but reuse needs the stronger reaction (revoke the whole family), so it must win.
    /// - Revoked comes before Expired, so a logged-out token is reported as revoked
    ///   even after its expiry time has passed.
    /// Kept here, in plain C#, so a unit test can check every case without a database.
    /// </summary>
    public RefreshTokenStatus Check(DateTimeOffset now)
    {
        if (WasReplaced)
            return RefreshTokenStatus.Reused;

        if (IsRevoked)
            return RefreshTokenStatus.Revoked;

        if (IsExpired(now))
            return RefreshTokenStatus.Expired;

        return RefreshTokenStatus.Usable;
    }

    /// <summary>
    /// Cancels the token. Pass the new token's hash when it is revoked because of a refresh;
    /// leave it null for logout.
    /// </summary>
    public void Revoke(DateTimeOffset now, string? replacedByTokenHash = null)
    {
        // Already revoked: keep the original time and link, so the chain stays intact.
        if (IsRevoked)
            return;

        RevokedAt = now;
        ReplacedByToken = replacedByTokenHash;
    }
}
