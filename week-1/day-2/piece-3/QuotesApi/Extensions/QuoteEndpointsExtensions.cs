using QuotesApi.Contracts;
using QuotesApi.Models;
using QuotesApi.Repositories;
using QuotesApi.Validation;

namespace QuotesApi.Extensions;

public static class QuoteEndpointsExtensions
{
    private const int DefaultPageSize = 10;
    private const int MaxPageSize = 100;

    public static IEndpointRouteBuilder MapQuoteEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/quotes");

        group.MapGet("/", GetQuotesAsync);
        group.MapPost("/", CreateQuoteAsync);
        group.MapGet("/{id:int}", GetQuoteByIdAsync);
        group.MapDelete("/{id:int}", DeleteQuoteAsync);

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

        return Results.Ok(new PagedResult<Quote>(items, pageNumber, pageSize, totalCount));
    }

    // The validator is injected by the DI container (transient), not created with "new".
    private static async Task<IResult> CreateQuoteAsync(
        CreateQuoteRequest request,
        IQuoteRepository repo,
        ICreateQuoteValidator validator,
        CancellationToken ct)
    {
        var errors = validator.Validate(request);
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
