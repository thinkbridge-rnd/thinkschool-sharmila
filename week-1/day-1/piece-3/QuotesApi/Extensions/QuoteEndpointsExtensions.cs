using QuotesApi.Contracts;
using QuotesApi.Models;
using QuotesApi.Repositories;

namespace QuotesApi.Extensions;

public static class QuoteEndpointsExtensions
{
    private const int DefaultPageSize = 10;
    private const int MaxPageSize = 100;
    private const int MaxAuthorLength = 100;
    private const int MaxTextLength = 1000;

    public static IEndpointRouteBuilder MapQuoteEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/quotes");

        group.MapGet("/", GetQuotesAsync);
        group.MapPost("/", CreateQuoteAsync);
        group.MapGet("/{id:int}", GetQuoteByIdAsync);
        group.MapDelete("/{id:int}", DeleteQuoteAsync);

        return app;
    }

    // page and size have defaults, so a missing value is not a binding failure.
    private static async Task<IResult> GetQuotesAsync(
        IQuoteRepository repo,
        CancellationToken ct,
        int page = 1,
        int size = DefaultPageSize)
    {
        var errors = new Dictionary<string, string[]>();

        if (page < 1)
            errors["page"] = ["Page must be 1 or greater."];

        if (size < 1 || size > MaxPageSize)
            errors["size"] = [$"Size must be between 1 and {MaxPageSize}."];

        if (errors.Count > 0)
            return Results.ValidationProblem(errors);

        var (items, totalCount) = await repo.GetPageAsync(page, size, ct);

        return Results.Ok(new PagedResult<Quote>(items, page, size, totalCount));
    }

    private static async Task<IResult> CreateQuoteAsync(
        CreateQuoteRequest request,
        IQuoteRepository repo,
        CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(request.Author))
            errors["author"] = ["Author is required."];
        else if (request.Author.Trim().Length > MaxAuthorLength)
            errors["author"] = [$"Author must be {MaxAuthorLength} characters or fewer."];

        if (string.IsNullOrWhiteSpace(request.Text))
            errors["text"] = ["Quote text is required."];
        else if (request.Text.Trim().Length > MaxTextLength)
            errors["text"] = [$"Quote text must be {MaxTextLength} characters or fewer."];

        if (errors.Count > 0)
            return Results.ValidationProblem(errors);

        var quote = new Quote
        {
            Author = request.Author!.Trim(),
            Text = request.Text!.Trim()
        };

        var created = await repo.AddAsync(quote, ct);

        return Results.Created($"/api/quotes/{created.Id}", created);
    }

    private static async Task<IResult> GetQuoteByIdAsync(
        int id, IQuoteRepository repo, CancellationToken ct)
    {
        var quote = await repo.GetByIdAsync(id, ct);

        return quote is null ? QuoteNotFound(id) : Results.Ok(quote);
    }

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
