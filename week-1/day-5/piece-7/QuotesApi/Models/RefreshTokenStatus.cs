namespace QuotesApi.Models;

/// <summary>
/// The answer to "can this refresh token be used right now?", as RefreshToken.Check gives it.
/// </summary>
public enum RefreshTokenStatus
{
    /// <summary>Not replaced, not revoked, not expired: the refresh may go ahead.</summary>
    Usable,

    /// <summary>
    /// Already used for a refresh before. Seeing it again means someone kept a copy of it,
    /// so the whole family of tokens after it must be revoked.
    /// </summary>
    Reused,

    /// <summary>Cancelled by logout. A normal "please log in again".</summary>
    Revoked,

    /// <summary>Too old. A normal "please log in again".</summary>
    Expired
}
