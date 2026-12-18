using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using QuotesApi.Contracts;
using QuotesApi.Data;
using QuotesApi.Models;
using QuotesApi.Time;

namespace QuotesApi.Auth;

/// <summary>
/// Everything about refresh tokens: issue on login, rotate on refresh, revoke on logout,
/// and detect reuse of an old token.
///
/// Rules:
/// - A refresh token lasts Jwt:RefreshTokenLifetime (7 days) and works exactly once.
/// - Every refresh revokes the old token and links it to the new one (ReplacedByToken).
/// - If a token that was already replaced is used again, it was copied (leaked): every token
///   after it in the chain is revoked, so whoever holds them must log in again.
/// </summary>
public sealed class RefreshTokenService
{
    /// <summary>Event id for the security log, so it is easy to search for or alert on.</summary>
    public static readonly EventId ReuseDetectedEvent = new(4001, "RefreshTokenReuseDetected");

    private readonly QuotesDbContext _db;
    private readonly TokenService _tokens;
    private readonly IClock _clock;
    private readonly JwtOptions _options;
    private readonly ILogger<RefreshTokenService> _logger;

    public RefreshTokenService(
        QuotesDbContext db,
        TokenService tokens,
        IClock clock,
        IOptionsSnapshot<JwtOptions> options,
        ILogger<RefreshTokenService> logger)
    {
        _db = db;
        _tokens = tokens;
        _clock = clock;
        // OPTIONS: this service is SCOPED (a new one for every request), so it takes
        // IOptionsSnapshot<JwtOptions>. The snapshot is read once per request: every refresh token
        // in one request uses the same lifetime, and the next request sees a changed
        // Jwt:RefreshTokenLifetime without restarting the app.
        _options = options.Value;
        _logger = logger;
    }

    public TimeSpan RefreshTokenLifetime => _options.RefreshTokenLifetime;

    /// <summary>Login: a new access token and a new refresh token (the start of a new family).</summary>
    public async Task<LoginResponse> IssueAsync(User user, CancellationToken ct)
    {
        var (refreshToken, row) = NewRefreshToken(user.Id, _clock.UtcNow);
        _db.RefreshTokens.Add(row);
        await _db.SaveChangesAsync(ct);

        return CreateResponse(user, refreshToken);
    }

    /// <summary>
    /// Refresh: checks the token and, if it is valid, returns a new pair and revokes the old token.
    /// Returns null when the token cannot be used (unknown, expired, revoked or reused).
    /// </summary>
    public async Task<LoginResponse?> RefreshAsync(string refreshToken, CancellationToken ct)
    {
        var stored = await FindAsync(refreshToken, ct);
        if (stored is null)
            return null;

        var now = _clock.UtcNow;

        // The token itself decides which case this is (see RefreshToken.Check).
        // This service only carries out the reaction that belongs to each case.
        var status = stored.Check(now);

        // Already used once: it has leaked, so revoke every token after it in the chain.
        if (status == RefreshTokenStatus.Reused)
        {
            await RevokeFamilyAsync(stored, now, ct);
            return null;
        }

        // Revoked by logout, or too old: a normal "please log in again".
        if (status != RefreshTokenStatus.Usable)
            return null;

        // FirstAsync, not FirstOrDefaultAsync: the user always exists here. RefreshTokens.UserId
        // is a foreign key with ON DELETE CASCADE (QuotesDbContext), so deleting a user also
        // deletes their tokens, and a token we just found cannot point at a missing user.
        // The old "if (user is null) return null;" could never run, so it was removed (Day 4 piece 2).
        var user = await _db.Users.AsNoTracking().FirstAsync(u => u.Id == stored.UserId, ct);

        // Rotate: new token in, old token revoked and linked to the new one.
        var (newRefreshToken, newRow) = NewRefreshToken(user.Id, now);
        _db.RefreshTokens.Add(newRow);
        stored.Revoke(now, newRow.Token);

        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another request revoked this same token between our read and our save
            // (two requests with one token at the same moment). Nothing of ours was saved.
            _db.ChangeTracker.Clear();

            var current = await FindAsync(refreshToken, ct);
            if (current is { WasReplaced: true })
                await RevokeFamilyAsync(current, now, ct);

            return null;
        }

        return CreateResponse(user, newRefreshToken);
    }

    /// <summary>
    /// Logout: revokes the token so it can never be used again. Unknown or already revoked
    /// tokens are ignored: the result for the caller is the same, the token does not work.
    /// </summary>
    public async Task RevokeAsync(string refreshToken, CancellationToken ct)
    {
        var stored = await FindAsync(refreshToken, ct);
        if (stored is null || stored.IsRevoked)
            return;

        stored.Revoke(_clock.UtcNow);

        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Someone else revoked it at the same moment. It is revoked either way.
        }
    }

    /// <summary>
    /// Follows the chain forward from the reused token (A -> B -> C ...) and revokes every token
    /// that is still active. Tokens before the reused one are already revoked (each was used once).
    /// </summary>
    private async Task RevokeFamilyAsync(RefreshToken reused, DateTimeOffset now, CancellationToken ct)
    {
        var family = new List<string>();
        var nextHash = reused.ReplacedByToken;

        // The Contains check stops the loop if the data were ever broken into a circle.
        while (nextHash is not null && !family.Contains(nextHash))
        {
            family.Add(nextHash);

            var hash = nextHash;
            nextHash = await _db.RefreshTokens
                .AsNoTracking()
                .Where(t => t.Token == hash)
                .Select(t => t.ReplacedByToken)
                .FirstOrDefaultAsync(ct);
        }

        // One UPDATE straight in the database for the whole family.
        var revokedCount = await _db.RefreshTokens
            .Where(t => family.Contains(t.Token) && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, (DateTimeOffset?)now), ct);

        // The security event. The token itself is never logged, only ids.
        _logger.LogWarning(ReuseDetectedEvent,
            "SECURITY: refresh token reuse detected for user {UserId} (token id {TokenId}). " +
            "The token was already replaced, so it has leaked. Revoked {RevokedCount} active token(s) " +
            "in the same family; the user must log in again.",
            reused.UserId, reused.Id, revokedCount);
    }

    private Task<RefreshToken?> FindAsync(string refreshToken, CancellationToken ct)
    {
        var hash = TokenService.HashRefreshToken(refreshToken);
        return _db.RefreshTokens.FirstOrDefaultAsync(t => t.Token == hash, ct);
    }

    private (string Token, RefreshToken Row) NewRefreshToken(int userId, DateTimeOffset now)
    {
        var token = TokenService.CreateRefreshToken();
        var row = RefreshToken.Create(TokenService.HashRefreshToken(token), userId, now.Add(RefreshTokenLifetime));
        return (token, row);
    }

    private LoginResponse CreateResponse(User user, string refreshToken) =>
        new(
            AccessToken: _tokens.CreateAccessToken(user),
            RefreshToken: refreshToken,
            ExpiresIn: (int)_tokens.AccessTokenLifetime.TotalSeconds);
}
