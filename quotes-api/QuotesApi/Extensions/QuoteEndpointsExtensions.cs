using System.Security.Claims;
using MediatR;
using Microsoft.Extensions.Caching.Hybrid;
using QuotesApi.Auth;
using QuotesApi.Caching;
using QuotesApi.Contracts;
using QuotesApi.Features.Quotes.Commands;
using QuotesApi.Features.Quotes.Queries;
using QuotesApi.Validation;

namespace QuotesApi.Extensions;

/// <summary>
/// /api/quotes, split into two paths (CQRS-lite):
/// - WRITE (POST, DELETE): sends a command. The command handler uses the Quote domain model,
///   so its rules (Quote.Create, soft delete) still decide what is allowed.
/// - READ  (GET): sends a query. The query handler skips the domain model and reads straight
///   from the database into a DTO shaped for the screen (QuoteListItem, QuoteDetails).
/// The endpoints only translate HTTP into a command/query and the answer back into HTTP.
/// ISender comes from MediatR; it finds the one handler for each command/query.
/// </summary>
public static class QuoteEndpointsExtensions
{
    public static IEndpointRouteBuilder MapQuoteEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/quotes");

        // Reading is open to everyone.
        group.MapGet("/", GetQuotesAsync);
        group.MapGet("/{id:int}", GetQuoteByIdAsync);

        // Week 2 day 6 piece 2: the SAME quote list, read with Dapper instead of EF Core,
        // so both can be load-tested side by side. Same paging rules, same JSON.
        group.MapGet("/dapper", GetQuotesWithDapperAsync);

        // Changing data asks for a POLICY by name, never for a role. The rules behind each name
        // are defined once in Program.cs. UseAuthorization checks them before the handler runs:
        // - no token / bad token           -> 401 (we don't know WHO you are)
        // - valid token, policy not met    -> 403 (we know who you are, but you CAN'T do this)
        group.MapPost("/", CreateQuoteAsync).RequireAuthorization(Policies.CanEditQuotes);
        group.MapDelete("/{id:int}", DeleteQuoteAsync).RequireAuthorization(Policies.CanDeleteOwnQuotes);

        return app;
    }

    // ---------- READ side (queries) ----------

    // page and size are nullable, so a missing ?page= or ?size= is not a binding failure.
    // They are not "= 1" defaults because C# requires optional parameters to come last,
    // and the rule is that the CancellationToken is always the last parameter.
    private static async Task<IResult> GetQuotesAsync(
        ISender sender,
        int? page,
        int? size,
        CancellationToken ct)
    {
        var pageNumber = page ?? PagingValidator.DefaultPage;
        var pageSize = size ?? PagingValidator.DefaultPageSize;

        // The rules live in PagingValidator, so they can be unit tested on their own.
        var errors = PagingValidator.Validate(pageNumber, pageSize);
        if (errors.Count > 0)
            return Results.ValidationProblem(errors);

        var result = await sender.Send(new GetQuotesQuery(pageNumber, pageSize), ct);

        return Results.Ok(result);
    }

    // Same as GetQuotesAsync, but the query handler uses Dapper and hand-written SQL.
    private static async Task<IResult> GetQuotesWithDapperAsync(
        ISender sender,
        int? page,
        int? size,
        CancellationToken ct)
    {
        var pageNumber = page ?? PagingValidator.DefaultPage;
        var pageSize = size ?? PagingValidator.DefaultPageSize;

        var errors = PagingValidator.Validate(pageNumber, pageSize);
        if (errors.Count > 0)
            return Results.ValidationProblem(errors);

        var result = await sender.Send(new GetQuotesWithDapperQuery(pageNumber, pageSize), ct);

        return Results.Ok(result);
    }

    private static async Task<IResult> GetQuoteByIdAsync(
        int id, ISender sender, CancellationToken ct)
    {
        var quote = await sender.Send(new GetQuoteByIdQuery(id), ct);

        return quote is null ? QuoteNotFound(id) : Results.Ok(quote);
    }

    // ---------- WRITE side (commands) ----------

    // The rules are not checked here: Quote.Create (called by the command handler) owns them.
    // The endpoint only translates a DomainError into the same 400 shape as before.
    // ClaimsPrincipal is the signed-in user; minimal APIs fill it in from HttpContext.User.
    // The owner comes from the TOKEN, never from the request body, so nobody can create a
    // quote in someone else's name.
    private static async Task<IResult> CreateQuoteAsync(
        CreateQuoteRequest request,
        ClaimsPrincipal user,
        ISender sender,
        HybridCache cache,
        ILogger<Program> logger,
        CancellationToken ct)
    {
        // The policy already let only signed-in users through, so this is a safety net
        // for a token that has neither "oid" nor "sub".
        var ownerId = UserKey.From(user);
        if (ownerId is null)
            return Results.Forbid();

        var result = await sender.Send(new CreateQuoteCommand(request.Author, request.Text, ownerId), ct);
        if (!result.IsSuccess)
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                [result.Error!.Field] = [result.Error.Message]
            });

        var created = result.Value!;

        // The new quote changes the list, so the cached pages are old now.
        await cache.ClearQuoteListAsync(logger);

        return Results.Created($"/api/quotes/{created.Id}", created);
    }

    // Soft delete: the quote is flagged, not removed. A second DELETE answers 404,
    // because the query filter already hides the deleted quote.
    // "Is this your quote?" is NOT checked here: the can-delete-own-quotes policy
    // (QuoteOwnerHandler) already checked it before this method was called.
    private static async Task<IResult> DeleteQuoteAsync(
        int id,
        ISender sender,
        HybridCache cache,
        ILogger<Program> logger,
        CancellationToken ct)
    {
        var deleted = await sender.Send(new DeleteQuoteCommand(id), ct);

        // The deleted quote must disappear from the cached pages too.
        if (deleted)
            await cache.ClearQuoteListAsync(logger);

        return deleted ? Results.NoContent() : QuoteNotFound(id);
    }

    private static IResult QuoteNotFound(int id) =>
        Results.Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "Quote not found",
            detail: $"No quote exists with id {id}.");
}
