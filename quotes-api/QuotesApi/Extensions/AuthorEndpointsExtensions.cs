using Microsoft.EntityFrameworkCore;
using QuotesApi.Contracts;
using QuotesApi.Data;

namespace QuotesApi.Extensions;

public static class AuthorEndpointsExtensions
{
    public static IEndpointRouteBuilder MapAuthorEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/authors");

        // Reading is open to everyone, like GET /api/quotes.
        group.MapGet("/summary-slow", GetSummarySlowAsync);

        return app;
    }

    // DELIBERATELY SLOW - performance exercise (profile a slow endpoint). Do not copy this pattern.
    // Problem 1 (N+1): one query gets the list of authors, then one more query runs per author.
    //   500 authors = 501 database round trips for one request.
    // Problem 2 (missing index): Quotes.Author has no index, so every per-author query
    //   has to scan the whole Quotes table to find that author's rows.
    private static async Task<IResult> GetSummarySlowAsync(QuotesDbContext db, CancellationToken ct)
    {
        // Query 1: all distinct author names.
        var authors = await db.Quotes
            .AsNoTracking()
            .Select(q => q.Author)
            .Distinct()
            .ToListAsync(ct);

        var summaries = new List<AuthorSummaryResponse>();

        // Queries 2..N+1: one query per author inside a loop (this is the N+1).
        foreach (var author in authors)
        {
            var quotes = await db.Quotes
                .AsNoTracking()
                .Where(q => q.Author == author)
                .OrderByDescending(q => q.CreatedAt)
                .ToListAsync(ct);

            var latest = quotes.FirstOrDefault();
            summaries.Add(new AuthorSummaryResponse(author, quotes.Count, latest?.Text, latest?.CreatedAt));
        }

        return Results.Ok(summaries);
    }
}
