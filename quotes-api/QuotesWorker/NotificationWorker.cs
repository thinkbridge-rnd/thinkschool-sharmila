using Azure.Messaging.ServiceBus;
using QuotesApi.Data;
using QuotesApi.Messaging;

namespace QuotesWorker;

/// <summary>Simulated: a short delay and a log line, no real message is sent.</summary>
public sealed class NotificationWorker(
    ServiceBusClient client, IServiceScopeFactory scopeFactory,
    IConfiguration configuration, ILogger<NotificationWorker> logger)
    : QuoteEventWorker("notifications", client, scopeFactory, configuration, logger)
{
    protected override async Task HandleAsync(QuoteCreatedEvent quoteEvent, QuotesDbContext db, CancellationToken ct)
    {
        await Task.Delay(TimeSpan.FromSeconds(2), ct);
        Logger.LogInformation("Notification sent for quote {QuoteId} (simulated)", quoteEvent.QuoteId);
    }
}
