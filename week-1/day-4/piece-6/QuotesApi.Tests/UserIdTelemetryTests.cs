using System.Net;
using System.Net.Http.Json;
using QuotesApi.Auth;
using QuotesApi.Contracts;
using QuotesApi.Repositories;

namespace QuotesApi.Tests;

/// <summary>
/// Day 4 piece 6: every log line of a signed-in request carries a "UserId" property.
/// App Insights stores log properties and scopes in customDimensions, so this is what makes
///   traces | where customDimensions.UserId == "local:1"
/// work. CapturedLogs is a provider of the same .NET logging pipeline as the App Insights
/// (OpenTelemetry) provider and gets the same scopes, so checking it here checks what App Insights gets.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class UserIdTelemetryTests
{
    private readonly SqlServerFixture _sqlServer;

    public UserIdTelemetryTests(SqlServerFixture sqlServer)
    {
        _sqlServer = sqlServer;
    }

    private static readonly CreateQuoteRequest NewQuote =
        new("Grace Hopper", "The most dangerous phrase is: we've always done it this way.");

    private static bool IsCreatedQuoteLog(CapturedLog log, int quoteId) =>
        log.Category == typeof(QuoteRepository).FullName &&
        log.Properties.TryGetValue("QuoteId", out var id) && Equals(id, quoteId);

    [Fact]
    public async Task Log_lines_of_a_signed_in_request_have_the_UserId()
    {
        await using var app = new AuthTestApp(_sqlServer);
        using var client = app.Factory.CreateClient();
        AuthTestApp.UseBearer(client, app.CreateToken(userId: 7, scopes: QuoteScopes.Write));

        var response = await client.PostAsJsonAsync("/api/quotes", NewQuote);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var quoteId = (await response.Content.ReadFromJsonAsync<QuoteResponse>())!.Id;

        // "Created quote {QuoteId} by {Author}" is written by QuoteRepository during the request.
        var log = Assert.Single(app.Logs.Entries, e => IsCreatedQuoteLog(e, quoteId));
        Assert.Equal<object?>(UserKey.LocalPrefix + "7", log.Properties["UserId"]);
        // The TraceId from piece 4/5 is still there next to it.
        Assert.True(log.Properties.ContainsKey("TraceId"));
    }

    [Fact]
    public async Task Each_request_gets_its_own_UserId()
    {
        // Two users on the same app: the UserId of one request must never leak into the next one.
        await using var app = new AuthTestApp(_sqlServer);
        using var client = app.Factory.CreateClient();

        var firstQuoteId = await CreateQuoteAsAsync(client, app.CreateToken(userId: 7, scopes: QuoteScopes.Write));
        var secondQuoteId = await CreateQuoteAsAsync(client, app.CreateToken(userId: 8, scopes: QuoteScopes.Write));

        var first = Assert.Single(app.Logs.Entries, e => IsCreatedQuoteLog(e, firstQuoteId));
        var second = Assert.Single(app.Logs.Entries, e => IsCreatedQuoteLog(e, secondQuoteId));
        Assert.Equal<object?>(UserKey.LocalPrefix + "7", first.Properties["UserId"]);
        Assert.Equal<object?>(UserKey.LocalPrefix + "8", second.Properties["UserId"]);
    }

    private static async Task<int> CreateQuoteAsAsync(HttpClient client, string token)
    {
        AuthTestApp.UseBearer(client, token);
        var response = await client.PostAsJsonAsync("/api/quotes", NewQuote);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<QuoteResponse>())!.Id;
    }
}
