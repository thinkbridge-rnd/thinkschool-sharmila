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
        group.MapGet("/summary", GetSummaryAsync);

        return app;
    }

    // Fixed version of the old /summary-slow endpoint.
    // Before: one query for the authors, then one query per author in a loop (N+1, 517 queries).
    // Now: ONE query. SQL Server groups by Author, counts the quotes and finds the latest one.
    // A projection is used (not Include) because Author is a column, not a related table,
    // and it reads only the columns the response needs. No tracking is needed for a projection.
    // The IX_Quotes_Author_CreatedAt index lets SQL Server read each author's rows in order.
    private static async Task<IResult> GetSummaryAsync(QuotesDbContext db, CancellationToken ct)
    {
        var summaries = await db.Quotes
            .GroupBy(q => q.Author)
            .Select(g => new AuthorSummaryResponse(
                g.Key,
                g.Count(),
                g.OrderByDescending(q => q.CreatedAt).Select(q => q.Text).FirstOrDefault(),
                g.Max(q => (DateTime?)q.CreatedAt)))
            .ToListAsync(ct);

        return Results.Ok(summaries);
    }
}