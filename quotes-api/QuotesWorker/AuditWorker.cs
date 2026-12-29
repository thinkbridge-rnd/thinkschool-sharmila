using Azure.Messaging.ServiceBus;
using QuotesApi.Data;
using QuotesApi.Messaging;
using QuotesApi.Models;

namespace QuotesWorker;

/// <summary>Adds an audit row. The base class saves it together with the "done" mark.</summary>
public sealed class AuditWorker(
    ServiceBusClient client, IServiceScopeFactory scopeFactory,
    IConfiguration configuration, ILogger<AuditWorker> logger)
    : QuoteEventWorker("audit", client, scopeFactory, configuration, logger)
{
    protected override Task HandleAsync(QuoteCreatedEvent quoteEvent, QuotesDbContext db, CancellationToken ct)
    {
        db.AuditEntries.Add(new AuditEntry
        {
            Action = "QuoteCreated",
            QuoteId = quoteEvent.QuoteId,
            OccurredAt = quoteEvent.OccurredAt
        });
        return Task.CompletedTask;
    }
}
