using QuotesApi.Contracts;
using QuotesApi.Models;
using QuotesApi.Repositories;

namespace QuotesApi.Extensions;

public static class QuoteEndpointsExtensions
{
    private const int DefaultPageSize = 10;
    private const int MaxPageSize = 100;

    public static IEndpointRouteBuilder MapQuoteEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/quotes");

        // Reading is open to everyone.
        group.MapGet("/", GetQuotesAsync);
        group.MapGet("/{id:int}", GetQuoteByIdAsync);

        // Changing data needs a valid JWT. Without one (or with an expired one)
        // the request stops at UseAuthorization with 401 and never reaches the handler.
        group.MapPost("/", CreateQuoteAsync).RequireAuthorization();
        group.MapDelete("/{id:int}", DeleteQuoteAsync).RequireAuthorization();

        return app;
    }

    // page and size are nullable, so a missing ?page= or ?size= is not a binding failure.
    // They are not "= 1" defaults because C# requires optional parameters to come last,
    // and the rule is that the CancellationToken is always the last parameter.
    private static async Task<IResult> GetQuotesAsync(
        IQuoteRepository repo,
        int? page,
        int? size,
        CancellationToken ct)
    {
        var pageNumber = page ?? 1;
        var pageSize = size ?? DefaultPageSize;

        var errors = new Dictionary<string, string[]>();

        if (pageNumber < 1)
            errors["page"] = ["Page must be 1 or greater."];

        if (pageSize < 1 || pageSize > MaxPageSize)
            errors["size"] = [$"Size must be between 1 and {MaxPageSize}."];

        if (errors.Count > 0)
            return Results.ValidationProblem(errors);

        var (items, totalCount) = await repo.GetPageAsync(pageNumber, pageSize, ct);

        var responses = items.Select(QuoteResponse.From).ToList();

        return Results.Ok(new PagedResult<QuoteResponse>(responses, pageNumber, pageSize, totalCount));
    }

    // The rules are no longer checked here: Quote.Create owns them.
    // The endpoint only translates a DomainError into the same 400 shape as before.
    private static async Task<IResult> CreateQuoteAsync(
        CreateQuoteRequest request,
        IQuoteRepository repo,
        CancellationToken ct)
    {
        var result = Quote.Create(request.Author, request.Text);
        if (!result.IsSuccess)
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                [result.Error!.Field] = [result.Error.Message]
            });

        var created = await repo.AddAsync(result.Value!, ct);

        return Results.Created($"/api/quotes/{created.Id}", QuoteResponse.From(created));
    }

    private static async Task<IResult> GetQuoteByIdAsync(
        int id, IQuoteRepository repo, CancellationToken ct)
    {
        var quote = await repo.GetByIdAsync(id, ct);

        return quote is null ? QuoteNotFound(id) : Results.Ok(QuoteResponse.From(quote));
    }

    // Soft delete: the quote is flagged, not removed. A second DELETE answers 404,
    // because the query filter already hides the deleted quote.
    private static async Task<IResult> DeleteQuoteAsync(
        int id, IQuoteRepository repo, CancellationToken ct)
    {
        var deleted = await repo.DeleteAsync(id, ct);

        return deleted ? Results.NoContent() : QuoteNotFound(id);
    }

    private static IResult QuoteNotFound(int id) =>
        Results.Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "Quote not found",
            detail: $"No quote exists with id {id}.");
}
