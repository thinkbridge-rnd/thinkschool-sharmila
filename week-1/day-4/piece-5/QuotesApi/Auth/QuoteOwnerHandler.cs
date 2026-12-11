using Microsoft.AspNetCore.Authorization;
using QuotesApi.Repositories;

namespace QuotesApi.Auth;

/// <summary>
/// Checks QuoteOwnerRequirement: is the caller the owner of the quote in the URL (/api/quotes/{id})?
///
/// The handler is created by DI (registered as SCOPED in Program.cs), so it can ask for any
/// service in its constructor. Here it gets the quote repository, the same scoped one the
/// endpoint uses in this request.
///
/// How a handler answers:
/// - context.Succeed(requirement): this rule is met.
/// - return without Succeed: this rule is NOT met, so the policy fails and the caller gets
///   403 Forbidden (or 401 if they are not logged in at all).
/// </summary>
public sealed class QuoteOwnerHandler : AuthorizationHandler<QuoteOwnerRequirement>
{
    private readonly IQuoteRepository _quotes;
    private readonly ILogger<QuoteOwnerHandler> _logger;

    public QuoteOwnerHandler(IQuoteRepository quotes, ILogger<QuoteOwnerHandler> logger)
    {
        _quotes = quotes;
        _logger = logger;
    }

    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context, QuoteOwnerRequirement requirement)
    {
        // For an endpoint protected with .RequireAuthorization(...), ASP.NET passes the
        // request's HttpContext as the "resource". Anything else: we cannot check, so we refuse.
        if (context.Resource is not HttpContext http)
            return;

        // Not logged in (or a token without an id): nothing to compare, so the rule is not met.
        // RequireAuthenticatedUser in the policy turns this into 401 instead of 403.
        var userKey = UserKey.From(context.User);
        if (userKey is null)
            return;

        // The {id:int} route constraint already guarantees a number, but read it safely anyway.
        if (!int.TryParse(http.Request.RouteValues["id"]?.ToString(), out var quoteId))
            return;

        var quote = await _quotes.GetByIdAsync(quoteId, http.RequestAborted);

        // No such quote (or already deleted): there is nothing to protect. We let the request
        // through so the endpoint answers 404, the same as before this piece. Quote ids are never
        // reused, so a quote that does not exist now cannot belong to someone else later.
        if (quote is null)
        {
            context.Succeed(requirement);
            return;
        }

        if (quote.IsOwnedBy(userKey))
        {
            context.Succeed(requirement);
            return;
        }

        // Not the owner: do not call Succeed. The policy fails and the caller gets 403.
        _logger.LogWarning(
            "User {UserKey} tried to change quote {QuoteId} owned by someone else", userKey, quoteId);
    }
}
