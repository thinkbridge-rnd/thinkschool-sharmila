using MediatR;
using QuotesApi.Repositories;

namespace QuotesApi.Features.Quotes.Commands;

/// <summary>
/// WRITE side: "soft-delete this quote".
/// Answers false when there is no (not-yet-deleted) quote with this id, so the endpoint can say 404.
/// Who may delete is checked before this runs, by the can-delete-own-quotes policy.
/// </summary>
public sealed record DeleteQuoteCommand(int Id) : IRequest<bool>;

public sealed class DeleteQuoteHandler : IRequestHandler<DeleteQuoteCommand, bool>
{
    private readonly IQuoteRepository _quotes;

    public DeleteQuoteHandler(IQuoteRepository quotes)
    {
        _quotes = quotes;
    }

    // The repository loads the quote, calls quote.Delete() (the domain decides what
    // "delete" means) and saves.
    public Task<bool> Handle(DeleteQuoteCommand command, CancellationToken ct) =>
        _quotes.DeleteAsync(command.Id, ct);
}
