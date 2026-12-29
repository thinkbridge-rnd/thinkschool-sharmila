using Azure.Messaging.ServiceBus;

namespace QuotesApi.Messaging;

public interface IQuoteEventPublisher
{
    Task PublishAsync(QuoteCreatedEvent quoteEvent, CancellationToken ct);
}

/// <summary>Sends the event to the Service Bus topic.</summary>
public sealed class ServiceBusQuoteEventPublisher : IQuoteEventPublisher
{
    private static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(10);

    private readonly ServiceBusSender _sender;
    private readonly ILogger<ServiceBusQuoteEventPublisher> _logger;

    public ServiceBusQuoteEventPublisher(
        ServiceBusClient client, IConfiguration configuration, ILogger<ServiceBusQuoteEventPublisher> logger)
    {
        var topicName = configuration["ServiceBus:TopicName"]
            ?? throw new InvalidOperationException("ServiceBus:TopicName is missing from configuration.");
        _sender = client.CreateSender(topicName);
        _logger = logger;
    }

    public async Task PublishAsync(QuoteCreatedEvent quoteEvent, CancellationToken ct)
    {
        var message = new ServiceBusMessage(BinaryData.FromObjectAsJson(quoteEvent))
        {
            // The consumer uses this id to skip duplicates.
            MessageId = quoteEvent.EventId.ToString(),
            Subject = nameof(QuoteCreatedEvent),
            ContentType = "application/json"
        };

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(SendTimeout);

        try
        {
            await _sender.SendMessageAsync(message, timeout.Token);
            _logger.LogInformation("Published message {MessageId} for quote {QuoteId}",
                message.MessageId, quoteEvent.QuoteId);
        }
        catch (Exception ex)
        {
            // The quote is already saved, so the request must not fail here.
            // Known gap: this message is lost. The outbox pattern fixes that.
            _logger.LogError(ex, "Could not publish message {MessageId} for quote {QuoteId}",
                message.MessageId, quoteEvent.QuoteId);
        }
    }
}

/// <summary>Used when no Service Bus connection string is set, e.g. in the tests.</summary>
public sealed class DisabledQuoteEventPublisher(ILogger<DisabledQuoteEventPublisher> logger) : IQuoteEventPublisher
{
    public Task PublishAsync(QuoteCreatedEvent quoteEvent, CancellationToken ct)
    {
        logger.LogWarning("Service Bus is not configured. Event for quote {QuoteId} was not sent",
            quoteEvent.QuoteId);
        return Task.CompletedTask;
    }
}
