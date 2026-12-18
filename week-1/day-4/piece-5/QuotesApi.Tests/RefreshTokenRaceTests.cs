using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Auth;
using QuotesApi.Contracts;
using QuotesApi.Data;

namespace QuotesApi.Tests;

/// <summary>
/// Day 4 piece 2: the catch (DbUpdateConcurrencyException) blocks in RefreshTokenService were
/// never run by any test. They handle two requests that use the SAME refresh token at the same
/// moment. RevokedAt is a concurrency token, so only the first save wins and the second one
/// gets DbUpdateConcurrencyException. These tests force that race on purpose
/// (RunOnceBeforeSaveInterceptor) and check what the losing request does.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class RefreshTokenRaceTests
{
    private readonly SqlServerFixture _sqlServer;

    public RefreshTokenRaceTests(SqlServerFixture sqlServer)
    {
        _sqlServer = sqlServer;
    }

    [Fact]
    public async Task Two_refreshes_with_the_same_token_at_once_are_treated_as_reuse_and_both_lose()
    {
        var interceptor = new RunOnceBeforeSaveInterceptor();
        await using var app = new AuthTestApp(_sqlServer, builder => RunOnceBeforeSaveInterceptor.AddTo(builder, interceptor));
        await app.SeedUserAsync();
        using var client = app.Factory.CreateClient();
        var token = (await app.LoginAsync(client)).RefreshToken;

        // Request B refreshes the same token while request A is about to save.
        LoginResponse? winner = null;
        interceptor.RunOnceBeforeNextSave(async () =>
        {
            using var scope = app.Factory.Services.CreateScope();
            var service = scope.ServiceProvider.GetRequiredService<RefreshTokenService>();
            winner = await service.RefreshAsync(token, CancellationToken.None);
        });

        // Request A.
        var response = await AuthTestApp.RefreshAsync(client, token);

        // B saved first, so B got a new pair. A lost the race and gets 401.
        Assert.NotNull(winner);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

        // A's new token was rolled back: only the login token and B's new token exist.
        Assert.Equal(2, await CountRefreshTokensAsync(app));

        // The same token was used twice, so it may have leaked: B's new token is revoked too,
        // and the security event is logged once.
        Assert.NotNull((await app.FindRefreshTokenRowAsync(winner.RefreshToken))!.RevokedAt);
        Assert.Single(app.Logs.Entries, e => e.EventId.Id == RefreshTokenService.ReuseDetectedEvent.Id);
    }

    [Fact]
    public async Task Refresh_that_loses_the_race_to_a_logout_returns_401_without_a_security_event()
    {
        var interceptor = new RunOnceBeforeSaveInterceptor();
        await using var app = new AuthTestApp(_sqlServer, builder => RunOnceBeforeSaveInterceptor.AddTo(builder, interceptor));
        await app.SeedUserAsync();
        using var client = app.Factory.CreateClient();
        var token = (await app.LoginAsync(client)).RefreshToken;

        // The user logs out (on another tab) while the refresh is about to save.
        interceptor.RunOnceBeforeNextSave(async () =>
        {
            using var scope = app.Factory.Services.CreateScope();
            var service = scope.ServiceProvider.GetRequiredService<RefreshTokenService>();
            await service.RevokeAsync(token, CancellationToken.None);
        });

        var response = await AuthTestApp.RefreshAsync(client, token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

        // The logout won: the token is revoked, but not replaced, and the refresh saved nothing.
        var row = await app.FindRefreshTokenRowAsync(token);
        Assert.NotNull(row!.RevokedAt);
        Assert.Null(row.ReplacedByToken);
        Assert.Equal(1, await CountRefreshTokensAsync(app));

        // A logout is not a leak, so no security event.
        Assert.DoesNotContain(app.Logs.Entries, e => e.EventId.Id == RefreshTokenService.ReuseDetectedEvent.Id);
    }

    [Fact]
    public async Task Two_logouts_with_the_same_token_at_once_both_return_204()
    {
        var interceptor = new RunOnceBeforeSaveInterceptor();
        await using var app = new AuthTestApp(_sqlServer, builder => RunOnceBeforeSaveInterceptor.AddTo(builder, interceptor));
        await app.SeedUserAsync();
        using var client = app.Factory.CreateClient();
        var token = (await app.LoginAsync(client)).RefreshToken;

        // A second logout revokes the token while the first one is about to save.
        interceptor.RunOnceBeforeNextSave(async () =>
        {
            using var scope = app.Factory.Services.CreateScope();
            var service = scope.ServiceProvider.GetRequiredService<RefreshTokenService>();
            await service.RevokeAsync(token, CancellationToken.None);
        });

        var response = await AuthTestApp.LogoutAsync(client, token);

        // Losing the race is not an error for the caller (not a 500): the token is revoked either way.
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.NotNull((await app.FindRefreshTokenRowAsync(token))!.RevokedAt);
        Assert.Equal(HttpStatusCode.Unauthorized, (await AuthTestApp.RefreshAsync(client, token)).StatusCode);
    }

    private static async Task<int> CountRefreshTokensAsync(AuthTestApp app)
    {
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
        return await db.RefreshTokens.CountAsync();
    }
}
