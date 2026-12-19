using MediatR;
using QuotesApi.Contracts;
using QuotesApi.Models;
using QuotesApi.Repositories;

namespace QuotesApi.Features.Quotes.Commands;

/// <summary>
/// WRITE side: "create this quote for this owner".
/// It carries only what the client may set (Author, Text) plus the owner taken from the token.
/// It answers with either the created quote or the rule that was broken (DomainError -> 400).
/// </summary>
public sealed record CreateQuoteCommand(string? Author, string? Text, string OwnerId)
    : IRequest<Result<QuoteResponse>>;

/// <summary>
/// Uses the Quote domain model, so the rules in Quote.Create (lengths, trimming, owner)
/// still decide what is valid. The repository only saves.
/// </summary>
public sealed class CreateQuoteHandler : IRequestHandler<CreateQuoteCommand, Result<QuoteResponse>>
{
    private readonly IQuoteRepository _quotes;

    public CreateQuoteHandler(IQuoteRepository quotes)
    {
        _quotes = quotes;
    }

    public async Task<Result<QuoteResponse>> Handle(CreateQuoteCommand command, CancellationToken ct)
    {
        var result = Quote.Create(command.Author, command.Text, command.OwnerId);
        if (!result.IsSuccess)
            return result.Error!;

        var created = await _quotes.AddAsync(result.Value!, ct);

        // The answer is the same small shape POST /api/quotes returned before (Id, Author, Text),
        // so the 201 response and every client that reads it stay the same.
        return QuoteResponse.From(created);
    }
}
