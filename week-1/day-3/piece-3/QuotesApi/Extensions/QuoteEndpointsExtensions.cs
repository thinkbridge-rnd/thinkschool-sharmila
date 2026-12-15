using System.Security.Claims;
using QuotesApi.Auth;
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

        // Changing data asks for a POLICY by name, never for a role. The rules behind each name
        // are defined once in Program.cs. UseAuthorization checks them before the handler runs:
        // - no token / bad token           -> 401 (we don't know WHO you are)
        // - valid token, policy not met    -> 403 (we know who you are, but you CAN'T do this)
        group.MapPost("/", CreateQuoteAsync).RequireAuthorization(Policies.CanEditQuotes);
        group.MapDelete("/{id:int}", DeleteQuoteAsync).RequireAuthorization(Policies.CanDeleteOwnQuotes);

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
    // ClaimsPrincipal is the signed-in user; minimal APIs fill it in from HttpContext.User.
    // The owner comes from the TOKEN, never from the request body, so nobody can create a
    // quote in someone else's name.
    private static async Task<IResult> CreateQuoteAsync(
        CreateQuoteRequest request,
        ClaimsPrincipal user,
        IQuoteRepository repo,
        CancellationToken ct)
    {
        // The policy already let only signed-in users through, so this is a safety net
        // for a token that has neither "oid" nor "sub".
        var ownerId = UserKey.From(user);
        if (ownerId is null)
            return Results.Forbid();

        var result = Quote.Create(request.Author, request.Text, ownerId);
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
    // "Is this your quote?" is NOT checked here: the can-delete-own-quotes policy
    // (QuoteOwnerHandler) already checked it before this method was called.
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
